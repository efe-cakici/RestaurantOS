using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RestaurantOS.Services;

// Public API unchanged: TableDetailView.xaml.cs can keep using these records.
public sealed record TableSceneItem(
    int GuestSeatNumber,
    VisualSeat Seat,
    TableProductDetail? Product,
    string ImagePath,
    double Size,
    double Left,
    double Top,
    Rect VisibleBounds,
    double ContactX,
    double ContactY,
    double RadiusX,
    double RadiusY)
{
    public bool IsCutlery => Product == null;
}

public sealed record TableSceneLayoutResult(
    IReadOnlyList<TableSceneItem> Items,
    IReadOnlyDictionary<int, int> HiddenProducts);

public static class TableSceneLayoutService
{
    // Fixed visual sizes. Order density never changes these scales.
    private const double FoodScale = 0.88;
    private const double CutleryScale = 1.08;
    private const int MaxVisibleProducts = 4;
    private const int MaskSize = 32;
    private const int GridStep = 4;
    private const double HalfGap = 1.0;
    private const int MaxPasses = 8;
    // Dense fallback only: keep the normal 4-unit raster and its layout intact.
    private const int DenseGridStep = 2;
    private const double DenseHalfGap = 0.0;
    // Calibrated against the existing 1024px cloth: outer tabletop, not hanging cloth.
    private const double DenseSurfaceLimit = 1.08;
    private const int DenseMaxPasses = 96;
    private const int MaxCachedTables = 64;

    private const double CenterX = TableSurfaceGeometry.CenterX;
    private const double CenterY = TableSurfaceGeometry.CenterY;
    private const double HalfWidth = TableSurfaceGeometry.HalfWidth;
    private const double HalfHeight = TableSurfaceGeometry.HalfHeight;

    private static readonly ConditionalWeakTable<BitmapSource, AlphaMask>
        Masks = new();

    private static readonly object CacheLock = new();
    private static readonly Dictionary<string, (string Key, TableSceneLayoutResult Result)>
        LayoutCache = new();

    private sealed class AlphaMask
    {
        public bool[,] Cells { get; } = new bool[MaskSize, MaskSize];
    }

    // A compact conservative silhouette raster. Each row fits in one ulong.
    // Local cell offsets are relative to the contact point of the item.
    private sealed record Raster(
        int OffsetX, int OffsetY, int Width, ulong[] Rows,
        double[] DiamondSupport);

    private sealed record AssetSpec(
        TableProductDetail? Product, string Path, VisualAssetMetrics Metrics,
        double Size, double Factor, double Width, double Height,
        double ContactRatio, double RadiusX, double RadiusY, Raster Shape, AlphaMask Mask);

    private sealed record GuestGroup(
        int GuestSeatNumber, VisualSeat Seat, int TotalProducts,
        List<AssetSpec> Selected, AssetSpec? Cutlery);

    private sealed record Position(
        int X, int Y, double Right, double Forward,
        double Edge, double OwnershipPenalty, double Score);

    private sealed record TaskSpec(
        GuestGroup Group, AssetSpec Asset, int Rank, List<Position> Positions,
        double TargetRight, double TargetForward, bool HasFood);

    private sealed record Placed(TaskSpec Task, Position Position, TableSceneItem Item);

    private sealed record Plan(
        List<Placed> Items, int CoveredGuests, int CutleryCount,
        int ProductCount, double Cost);

    // Only occupied alpha cells block placement. Four-unit cells keep collision
    // checking bounded and conservative without pairwise pixel scanning.
    private sealed class Occupancy
    {
        private readonly ulong[,] _rows;
        private readonly int _step, _gridSize, _wordCount;

        public Occupancy(int step = GridStep)
        {
            _step = step;
            _gridSize = 1024 / step;
            _wordCount = (_gridSize + 63) / 64;
            _rows = new ulong[_gridSize, _wordCount];
        }

        private Occupancy(int step, ulong[,] rows)
        {
            _step = step;
            _gridSize = 1024 / step;
            _wordCount = (_gridSize + 63) / 64;
            _rows = rows;
        }

        public Occupancy Copy() => new(_step, (ulong[,])_rows.Clone());

        public void Block(Rect rect)
        {
            rect.Inflate(2, 2);
            int left = Math.Clamp((int)Math.Floor(rect.Left / _step), 0, _gridSize);
            int right = Math.Clamp((int)Math.Ceiling(rect.Right / _step), 0, _gridSize);
            int top = Math.Clamp((int)Math.Floor(rect.Top / _step), 0, _gridSize);
            int bottom = Math.Clamp((int)Math.Ceiling(rect.Bottom / _step), 0, _gridSize);
            for (int y = top; y < bottom; y++)
                for (int x = left; x < right; x++)
                    _rows[y, x >> 6] |= 1UL << (x & 63);
        }

        public bool CanPlace(Raster shape, int gx, int gy)
        {
            int x = gx + shape.OffsetX;
            int y = gy + shape.OffsetY;
            if (x < 0 || y < 0 || x + shape.Width > _gridSize ||
                y + shape.Rows.Length > _gridSize)
                return false;

            int word = x >> 6;
            int shift = x & 63;
            for (int row = 0; row < shape.Rows.Length; row++)
            {
                ulong bits = shape.Rows[row];
                if ((_rows[y + row, word] & (bits << shift)) != 0)
                    return false;
                if (shift != 0)
                {
                    ulong high = bits >> (64 - shift);
                    if (high != 0 &&
                        (word + 1 >= _wordCount ||
                         (_rows[y + row, word + 1] & high) != 0))
                        return false;
                }
            }
            return true;
        }

        public void Add(Raster shape, int gx, int gy)
        {
            int x = gx + shape.OffsetX;
            int y = gy + shape.OffsetY;
            int word = x >> 6;
            int shift = x & 63;
            for (int row = 0; row < shape.Rows.Length; row++)
            {
                ulong bits = shape.Rows[row];
                _rows[y + row, word] |= bits << shift;
                if (shift != 0)
                {
                    ulong high = bits >> (64 - shift);
                    if (high != 0)
                        _rows[y + row, word + 1] |= high;
                }
            }
        }
    }

    private static bool IsBeverage(TableProductDetail? product) =>
        string.Equals(product?.CategoryCode, "BV", StringComparison.OrdinalIgnoreCase);

    private static int Priority(TableProductDetail product) =>
        product.CategoryCode?.ToUpperInvariant() switch
        {
            "MC" => 0, "ST" => 1, "DS" => 2, "BV" => 3, _ => 4
        };

    private static AssetSpec? CreateAsset(TableProductDetail? product, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        var source = VisualAssetService.GetImage(path);
        var m = VisualAssetMetricsService.GetMetrics(path);
        if (source == null || m == null || !m.HasVisiblePixels) return null;

        bool cutlery = product == null;
        bool beverage = IsBeverage(product);

        double size = cutlery
            ? TableAssetSizingService.GetCutleryCanvasSize(path) * CutleryScale
            : TableAssetSizingService.GetFoodCanvasSize(product!) * FoodScale;

        if (!double.IsFinite(size) || size <= 0) return null;

        double factor = size / Math.Max(m.PixelWidth, m.PixelHeight);
        double w = m.VisibleWidth * factor;
        double h = m.VisibleHeight * factor;
        double ratio = cutlery ? 0.50 : beverage ? 0.90 : 0.78;

        double rx = cutlery ? w * 0.50 : beverage ? w * 0.40 : w * 0.47;
        double ry = cutlery ? h * 0.50 : beverage
            ? Math.Min(h * 0.13, w * 0.22)
            : Math.Min(h * 0.30, w * 0.27);

        var mask = Masks.GetValue(source, bitmap => MeasureMask(bitmap, m));
        var raster = CreateRaster(mask, w, h, ratio);
        if (raster == null) return null;

        return new AssetSpec(product, path, m, size, factor, w, h,
            ratio, rx, ry, raster, mask);
    }

    private static AlphaMask MeasureMask(BitmapSource source, VisualAssetMetrics metrics)
    {
        BitmapSource bitmap = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var bounds = metrics.VisibleBounds;
        int stride = checked(bounds.Width * 4);
        var pixels = new byte[checked(stride * bounds.Height)];
        bitmap.CopyPixels(bounds, pixels, stride, 0);
        var mask = new AlphaMask();
        for (int y = 0; y < bounds.Height; y++)
        {
            int gy = y * MaskSize / bounds.Height;
            for (int x = 0; x < bounds.Width; x++)
            {
                if (pixels[y * stride + x * 4 + 3] < 16) continue;
                int gx = x * MaskSize / bounds.Width;
                mask.Cells[gx, gy] = true;
            }
        }
        return mask;
    }

    private static Raster? CreateRaster(AlphaMask mask, double w, double h, double ratio,
        int step = GridStep, double halfGap = HalfGap)
    {
        double left = -w / 2;
        double top = -h * ratio;

        int minX = (int)Math.Floor((left - halfGap) / step);
        int minY = (int)Math.Floor((top - halfGap) / step);
        int maxX = (int)Math.Ceiling((left + w + halfGap) / step);
        int maxY = (int)Math.Ceiling((top + h + halfGap) / step);

        int width = maxX - minX;
        int height = maxY - minY;
        if (width <= 0 || width > 64 || height <= 0 || height > 1024 / step)
            return null;

        var rows = new ulong[height];
        var support = new double[]
        {
            double.NegativeInfinity, double.NegativeInfinity,
            double.NegativeInfinity, double.NegativeInfinity
        };

        // Compute the actual four diamond support projections of the alpha
        // silhouette, not the corners of its enclosing rectangle.
        for (int y = 0; y < MaskSize; y++)
        {
            for (int x = 0; x < MaskSize; x++)
            {
                if (!mask.Cells[x, y]) continue;

                double x0 = left + w * x / MaskSize;
                double x1 = left + w * (x + 1) / MaskSize;
                double y0 = top + h * y / MaskSize;
                double y1 = top + h * (y + 1) / MaskSize;

                support[0] = Math.Max(support[0],  x1 / HalfWidth + y1 / HalfHeight);
                support[1] = Math.Max(support[1],  x1 / HalfWidth - y0 / HalfHeight);
                support[2] = Math.Max(support[2], -x0 / HalfWidth + y1 / HalfHeight);
                support[3] = Math.Max(support[3], -x0 / HalfWidth - y0 / HalfHeight);

                int gx0 = (int)Math.Floor((x0 - halfGap) / step) - minX;
                int gx1 = (int)Math.Ceiling((x1 + halfGap) / step) - minX;
                int gy0 = (int)Math.Floor((y0 - halfGap) / step) - minY;
                int gy1 = (int)Math.Ceiling((y1 + halfGap) / step) - minY;

                gx0 = Math.Clamp(gx0, 0, width);
                gx1 = Math.Clamp(gx1, 0, width);
                gy0 = Math.Clamp(gy0, 0, height);
                gy1 = Math.Clamp(gy1, 0, height);

                ulong bits = 0;
                for (int gx = gx0; gx < gx1; gx++)
                    bits |= 1UL << gx;
                for (int gy = gy0; gy < gy1; gy++)
                    rows[gy] |= bits;
            }
        }

        if (double.IsNegativeInfinity(support[0])) return null;
        return new Raster(minX, minY, width, rows, support);
    }

    public static TableSceneLayoutResult Build(
        TableDetailSnapshot snapshot, TableCharacterLayout characterLayout)
    {
        string tableKey = snapshot.TableId.ToString();

        if (snapshot.Status == TableDetailState.Available)
        {
            lock (CacheLock) LayoutCache.Remove(tableKey);
            return new TableSceneLayoutResult(
                Array.Empty<TableSceneItem>(), new Dictionary<int, int>());
        }

        // Status is deliberately excluded: identical guest/order data must
        // keep the same geometry in Preparing, Occupied and Cleaning.
        string key = JsonSerializer.Serialize(new
        {
            snapshot.TableSessionId,
            snapshot.OrderId,
            Assignments = characterLayout.Assignments
                .OrderBy(a => a.GuestSeatNumber)
                .Select(a => new { a.GuestSeatNumber, a.VisualSeat }).ToArray(),
            Guests = snapshot.Guests.OrderBy(g => g.SeatNumber).Select(g => new
            {
                g.SeatNumber,
                Products = g.Products.OrderBy(p => p.OrderItemId).Select(p => new
                {
                    p.OrderItemId, p.ItemCode, p.ItemName, p.CategoryCode,
                    p.Quantity, p.UnitPriceCents, p.LineTotalCents
                }).ToArray()
            }).ToArray()
        });

        lock (CacheLock)
        {
            if (LayoutCache.TryGetValue(tableKey, out var entry) && entry.Key == key)
                return entry.Result;
        }

        var result = BuildCore(snapshot, characterLayout);

        lock (CacheLock)
        {
            if (LayoutCache.Count >= MaxCachedTables &&
                !LayoutCache.ContainsKey(tableKey))
                LayoutCache.Remove(LayoutCache.Keys.First());

            LayoutCache[tableKey] = (key, result);
        }

        return result;
    }

    private static TableSceneLayoutResult BuildCore(
        TableDetailSnapshot snapshot, TableCharacterLayout characterLayout)
    {
        var groups = new List<GuestGroup>();
        foreach (var assignment in characterLayout.Assignments)
        {
            var guest = snapshot.Guests.FirstOrDefault(
                g => g.SeatNumber == assignment.GuestSeatNumber);
            if (guest == null) continue;

            var ordered = guest.Products.Where(p => p.Quantity > 0)
                .OrderBy(Priority).ThenBy(p => p.OrderItemId).ToArray();

            var selected = ordered.SelectMany(p =>
                Enumerable.Repeat(p, Math.Min(p.Quantity, MaxVisibleProducts)))
                .Take(MaxVisibleProducts).ToList();

            // Preserve one beverage in the visual selection when there is one.
            var beverage = ordered.FirstOrDefault(IsBeverage);
            if (beverage != null && selected.Count == MaxVisibleProducts &&
                !selected.Any(IsBeverage))
                selected[^1] = beverage;

            var assets = new List<AssetSpec>();
            var loaded = new Dictionary<string, AssetSpec>();
            foreach (var product in selected)
            {
                var path = TableDetailLayout.GetFoodImagePath(product.ItemCode);
                if (string.IsNullOrWhiteSpace(path)) continue;

                if (!loaded.TryGetValue(path, out var asset))
                {
                    var created = CreateAsset(product, path);
                    if (created == null) continue;
                    asset = created;
                    loaded[path] = asset;
                }

                // Repeated units may share the raster, never the order row.
                assets.Add(asset with { Product = product });
            }

            var cutlery = ordered.Any(p => !IsBeverage(p))
                ? CreateAsset(null, TableCutleryService.GetImagePath(assignment.VisualSeat))
                : null;

            groups.Add(new GuestGroup(guest.SeatNumber, assignment.VisualSeat,
                ordered.Sum(p => p.Quantity), assets, cutlery));
        }

        if (groups.Count == 0)
            return new TableSceneLayoutResult(
                Array.Empty<TableSceneItem>(), new Dictionary<int, int>());

        // Protect the same character areas during Cleaning to avoid layout jumps.
        var blocked = new Occupancy();
        foreach (var area in GetProtectedAreas(characterLayout))
            blocked.Block(area);

        var occupiedSeats = groups.Select(g => g.Seat).ToHashSet();
        var cutleryTasks = new List<TaskSpec>();
        var productTasks = new List<TaskSpec>();

        foreach (var group in groups)
        {
            if (group.Cutlery != null)
            {
                cutleryTasks.Add(CreateTask(group, group.Cutlery, 0,
                    48, -35, false, occupiedSeats, blocked));
            }

            var foods = group.Selected.Where(a => !IsBeverage(a.Product)).ToArray();
            var drinks = group.Selected.Where(a => IsBeverage(a.Product)).ToArray();
            var slots = TableServiceTemplate.GetSlots(foods.Length, drinks.Length);

            int fi = 0, bi = 0;
            foreach (var slot in slots)
            {
                bool isDrink = slot.Type == ServiceSlotType.Beverage;
                var asset = isDrink ? drinks[bi++] : foods[fi++];

                // One unit for each guest first, then drinks and remaining food.
                int rank = isDrink
                    ? (foods.Length == 0 ? bi - 1 : bi * 2 - 1)
                    : (fi - 1) * 2;

                // Move the old template outward toward the customer.
                // Slot.Forward still distinguishes a second row.
                double right = slot.Right;
                double forward = slot.Forward * 0.9 - 28;
                productTasks.Add(CreateTask(group, asset, rank,
                    right, forward, foods.Length > 0, occupiedSeats, blocked));
            }
        }

        var seats = groups.Select(g => g.Seat).OrderBy(s => (int)s).ToArray();
        Plan? best = null;
        int requiredCutlery = cutleryTasks.Count;
        int requiredProducts = productTasks.Count;
        int requiredCovered = productTasks.Select(t => t.Group.GuestSeatNumber).Distinct().Count();

        // First try complete, compact service groups. If neither compact stage
        // succeeds, keep the original normal/dense solvers unchanged.
        if (seats.Length <= 2)
            best = TrySparseLayout(cutleryTasks, productTasks, seats, blocked,
                requiredCovered, requiredCutlery, requiredProducts);

        best ??= TryCompactLayout(cutleryTasks, productTasks, seats, blocked,
            requiredCovered, requiredCutlery, requiredProducts, flexible: false)
            ?? TryCompactLayout(cutleryTasks, productTasks, seats, blocked,
                requiredCovered, requiredCutlery, requiredProducts, flexible: true);

        // The original normal solver is only needed when compact placement fails.
        bool needsNormalLayout = best == null;
        for (int pass = 0; needsNormalLayout && pass < MaxPasses; pass++)
        {
            var grid = blocked.Copy();
            var placed = new List<Placed>();
            int rotation = pass % seats.Length;
            int mode = pass % 4;

            int SeatOrder(VisualSeat seat)
            {
                int index = Array.IndexOf(seats, seat);
                return (index - rotation + seats.Length) % seats.Length;
            }

            foreach (var task in cutleryTasks.OrderBy(t => SeatOrder(t.Group.Seat)))
                PlaceTask(task, grid, placed, mode);

            // The smallest rank is the first food/drink of each guest.
            // Different seat orders improve dense layouts without random changes.
            var sortedProducts = productTasks.OrderBy(t => t.Rank)
                .ThenBy(t => pass >= 4 ? -SeatOrder(t.Group.Seat) : SeatOrder(t.Group.Seat))
                .ToArray();

            foreach (var task in sortedProducts)
                PlaceTask(task, grid, placed, 0);

            int cutleryCount = placed.Count(p => p.Item.IsCutlery);
            int productCount = placed.Count - cutleryCount;
            int covered = placed.Where(p => !p.Item.IsCutlery)
                .Select(p => p.Item.GuestSeatNumber).Distinct().Count();

            var plan = new Plan(placed, covered, cutleryCount, productCount,
                placed.Sum(p => p.Position.Score));

            if (best == null || IsBetter(plan, best))
                best = plan;

            if (covered == requiredCovered && cutleryCount == requiredCutlery &&
                productCount == requiredProducts)
                break;
        }

        // The fast normal layout remains unchanged when every item fits.
        // Only dense orders with missing physical items use the fine-grid solver.
        if (best == null || best.ProductCount < requiredProducts ||
            best.CutleryCount < requiredCutlery)
        {
            var dense = TryDenseLayout(cutleryTasks, productTasks,
                occupiedSeats, GetProtectedAreas(characterLayout), seats,
                requiredCovered, requiredCutlery, requiredProducts, best);
            if (dense != null && (best == null || IsBetter(dense, best)))
                best = dense;
        }

        var items = best?.Items.Select(p => p.Item).ToArray()
            ?? Array.Empty<TableSceneItem>();

        var hidden = groups.ToDictionary(g => g.GuestSeatNumber,
            g => Math.Max(0, g.TotalProducts -
                items.Count(i => i.GuestSeatNumber == g.GuestSeatNumber && !i.IsCutlery)));

        foreach (var group in groups)
        {
            if (group.Cutlery != null &&
                !items.Any(i => i.GuestSeatNumber == group.GuestSeatNumber && i.IsCutlery))
                System.Diagnostics.Debug.WriteLine(
                    $"No safe fixed-size cutlery position: guest {group.GuestSeatNumber}");
        }

        return new TableSceneLayoutResult(
            Array.AsReadOnly(items),
            new System.Collections.ObjectModel.ReadOnlyDictionary<int, int>(hidden));
    }

    // Seat-local service for one or two guests. Only a complete plan may replace
    // the existing compact/normal/dense path. All positions are drawn from the
    // existing statically validated candidates; the same raster checks apply.
    private sealed record SparseSlot(TaskSpec Task, double Right, double Forward);
    private sealed record SparseOption(Position Position, double Cost);
    private sealed record SparseState(Occupancy Grid, List<Placed> Items, double Cost);

    private static Plan? TrySparseLayout(
        List<TaskSpec> cutleryTasks, List<TaskSpec> productTasks,
        VisualSeat[] seats, Occupancy blocked, int requiredCovered,
        int requiredCutlery, int requiredProducts)
    {
        if (seats.Length == 0 || seats.Length > 2 || requiredProducts == 0)
            return null;

        // Three bounded variants, each with fixed seat-local target slots.
        // Try the opposite seat order as well, so adjacent seats do not depend
        // on whichever guest happened to be enumerated first.
        const int beamWidth = 10;
        const int choicesPerState = 4;
        Plan? best = null;

        for (int variant = 0; variant < 3; variant++)
        {
            var slots = new List<SparseSlot>();
            foreach (var seat in seats)
            {
                var foods = productTasks.Where(t => t.Group.Seat == seat &&
                    !IsBeverage(t.Asset.Product)).OrderBy(t => t.Rank).ToArray();
                var drinks = productTasks.Where(t => t.Group.Seat == seat &&
                    IsBeverage(t.Asset.Product)).OrderBy(t => t.Rank).ToArray();
                var cutlery = cutleryTasks.FirstOrDefault(t => t.Group.Seat == seat);
                if (foods.Length + drinks.Length == 0)
                {
                    if (cutlery != null) return null;
                    continue;
                }

                // The napkin is a fixed slot beside the customer, independent
                // of the rightmost food or drink. It never follows a stray item.
                if (cutlery != null)
                    slots.Add(new SparseSlot(cutlery, variant == 0 ? 48 : variant == 1 ? 36 : 50,
                        variant == 0 ? -35 : variant == 1 ? -45 : -30));

                for (int i = 0; i < foods.Length; i++)
                {
                    (double right, double forward) = (foods.Length, i) switch
                    {
                        (1, _) => (-12, -10),
                        (2, 0) => (-28, -12),
                        (2, 1) => (28, 34),
                        (3, 0) => (-26, -12),
                        (3, 1) => (32, 28),
                        (3, 2) => (-30, 72),
                        (4, 0) => (-34, -12),
                        (4, 1) => (32, 12),
                        (4, 2) => (-34, 70),
                        _ => (32, 80)
                    };
                    if (variant == 1 && i > 0)
                    {
                        right = -right;
                        forward += 8;
                    }
                    slots.Add(new SparseSlot(foods[i], right, forward));
                }

                for (int i = 0; i < drinks.Length; i++)
                {
                    double right, forward;
                    if (foods.Length == 0)
                    {
                        // Drinks-only orders remain centered as a service group.
                        right = (i - (drinks.Length - 1) / 2.0) * 34;
                        forward = -12;
                        if (variant == 1 && drinks.Length >= 3)
                        {
                            int rowCount = Math.Min(2, drinks.Length);
                            right = ((i % 2) - (rowCount - 1) / 2.0) * 38;
                            forward = i < 2 ? -12 : 42;
                        }
                    }
                    else
                    {
                        right = i == 0 ? 22 : i == 1 ? 58 : 40;
                        forward = i == 0 ? 55 : i == 1 ? 50 : 90;
                        forward += 12 * variant;
                    }
                    slots.Add(new SparseSlot(drinks[i], right, forward));
                }
            }

            // Pre-sort candidate locations once per slot, not once per beam state.
            var options = slots.Select(slot => GetSparseOptions(slot, seats, variant))
                .ToArray();
            if (options.Any(list => list.Count == 0)) continue;

            for (int order = 0; order < seats.Length; order++)
            {
                int SeatOrder(VisualSeat seat) =>
                    (Array.IndexOf(seats, seat) - order + seats.Length) % seats.Length;

                var indices = Enumerable.Range(0, slots.Count)
                    .OrderBy(i => slots[i].Task.Asset.Product == null ? 0 : 1)
                    .ThenBy(i => SeatOrder(slots[i].Task.Group.Seat))
                    .ThenBy(i => IsBeverage(slots[i].Task.Asset.Product) ? 1 : 0)
                    .ThenBy(i => slots[i].Task.Rank).ToArray();

                var states = new List<SparseState>
                {
                    new SparseState(blocked.Copy(), new List<Placed>(), 0)
                };
                foreach (int index in indices)
                {
                    var slot = slots[index];
                    var next = new List<SparseState>();
                    foreach (var state in states)
                    {
                        var chosen = new List<Position>();
                        foreach (var option in options[index])
                        {
                            var p = option.Position;
                            // Keep alternatives spatially distinct. Do not spend
                            // the entire beam on adjacent four-unit grid points.
                            if (chosen.Any(q =>
                                (p.X - q.X) * (p.X - q.X) +
                                (p.Y - q.Y) * (p.Y - q.Y) < 9)) continue;
                            if (!state.Grid.CanPlace(slot.Task.Asset.Shape, p.X, p.Y))
                                continue;

                            var grid = state.Grid.Copy();
                            grid.Add(slot.Task.Asset.Shape, p.X, p.Y);
                            var items = new List<Placed>(state.Items)
                            {
                                new Placed(slot.Task, p, CreateItem(slot.Task.Group,
                                    slot.Task.Asset, p.X * GridStep, p.Y * GridStep))
                            };
                            next.Add(new SparseState(grid, items, state.Cost + option.Cost));
                            chosen.Add(p);
                            if (chosen.Count >= choicesPerState) break;
                        }
                    }
                    states = next.OrderBy(s => s.Cost).Take(beamWidth).ToList();
                    if (states.Count == 0) break;
                }

                foreach (var state in states)
                {
                    int c = state.Items.Count(p => p.Item.IsCutlery);
                    int n = state.Items.Count - c;
                    int covered = state.Items.Where(p => !p.Item.IsCutlery)
                        .Select(p => p.Item.GuestSeatNumber).Distinct().Count();
                    if (c != requiredCutlery || n != requiredProducts ||
                        covered != requiredCovered) continue;
                    var plan = new Plan(state.Items, covered, c, n, state.Cost);
                    if (best == null || IsBetter(plan, best)) best = plan;
                }
            }
            // A complete strict service is preferable to the wider variant.
            if (best != null) return best;
        }
        return null;
    }

    private static List<SparseOption> GetSparseOptions(
        SparseSlot slot, VisualSeat[] seats, int variant)
    {
        var task = slot.Task;
        var origin = TableSeatGeometry.GetGeometry(task.Group.Seat).Origin;
        bool cutlery = task.Asset.Product == null;
        bool beverage = IsBeverage(task.Asset.Product);
        var options = new List<SparseOption>();
        foreach (var p in task.Positions)
        {
            double x = p.X * GridStep, y = p.Y * GridStep;
            double dx = x - origin.X, dy = y - origin.Y;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            // Keep the service around its seat, not across the table. The
            // wider variant relaxes this only for physically larger orders.
            if (distance > (cutlery ? (variant == 0 ? 76 : variant == 1 ? 94 : 96) :
                (variant == 0 ? 112 : variant == 1 ? 135 : 145))) continue;
            if (p.Forward < -85 || p.Forward > (variant == 0 ? 120 : variant == 1 ? 145 : 155) ||
                Math.Abs(p.Right) > (variant == 0 ? 112 : variant == 1 ? 140 : 150)) continue;
            if (cutlery && (p.Right < (variant == 0 ? 8 : 0) ||
                p.Forward > (variant == 0 ? 12 : variant == 1 ? 25 : 30))) continue;

            // Divide the space between the actual occupied seat origins, also
            // when they are diagonal. A small tolerance permits natural groups.
            bool crosses = false;
            double crossingPenalty = 0;
            foreach (var other in seats)
            {
                if (other == task.Group.Seat) continue;
                var o = TableSeatGeometry.GetGeometry(other).Origin;
                double sx = o.X - origin.X, sy = o.Y - origin.Y;
                double length = Math.Sqrt(sx * sx + sy * sy);
                if (length < 0.001) continue;
                double cross = ((x - (origin.X + o.X) / 2) * sx +
                    (y - (origin.Y + o.Y) / 2) * sy) / length;
                if (cross > (cutlery ? (variant == 2 ? 12 : 4) : (variant == 0 ? 10 : variant == 1 ? 20 : 36)))
                {
                    crosses = true;
                    break;
                }
                crossingPenalty += Math.Max(0, cross) * 2;
            }
            if (crosses) continue;

            double dr = Math.Abs(p.Right - slot.Right);
            double df = Math.Abs(p.Forward - slot.Forward);
            if (dr > (variant == 0 ? 65 : variant == 1 ? 95 : 105) ||
                df > (variant == 0 ? 62 : variant == 1 ? 90 : 105)) continue;
            double cost = dr * 0.90 + df * 1.10 + distance * 0.20 + crossingPenalty;
            if (cutlery) cost += Math.Max(0, p.Forward + 20) * 1.4;
            if (beverage && task.HasFood) cost += Math.Max(0, -p.Right) * 1.5;
            options.Add(new SparseOption(p, cost));
        }
        return options.OrderBy(o => o.Cost).ThenBy(o => o.Position.Y)
            .ThenBy(o => o.Position.X).ToList();
    }

    // Complete-service fast path. The existing task positions already enforce
    // tabletop bounds, character protection and the original 4-unit raster.
    // Never accept an incomplete compact plan or resize an asset.
    private static Plan? TryCompactLayout(
        List<TaskSpec> cutleryTasks, List<TaskSpec> productTasks,
        VisualSeat[] seats, Occupancy blocked, int requiredCovered,
        int requiredCutlery, int requiredProducts, bool flexible)
    {
        if (requiredProducts == 0 || seats.Length == 0)
            return null;

        // No new position lists or recursive search: reuse the normal candidates.
        var groups = seats.Select(seat => new
        {
            Seat = seat,
            Products = productTasks.Where(t => t.Group.Seat == seat)
                .OrderBy(t => IsBeverage(t.Asset.Product) ? 1 : 0)
                .ThenBy(t => t.Rank).ToArray(),
            Cutlery = cutleryTasks.FirstOrDefault(t => t.Group.Seat == seat)
        }).ToArray();

        // Missing food assets can produce cutlery-only tasks. Let the original
        // solver handle those unusual orders instead of inventing an anchor.
        if (groups.Any(g => g.Products.Length == 0 && g.Cutlery != null))
            return null;

        int passes = flexible ? 6 : 4;
        for (int pass = 0; pass < passes; pass++)
        {
            var grid = blocked.Copy();
            var placed = new List<Placed>();
            bool complete = true;

            // Rotate seat order to prevent the same seat taking scarce space first.
            int rotation = pass % groups.Length;
            for (int index = 0; index < groups.Length; index++)
            {
                var group = groups[(index + rotation) % groups.Length];
                if (group.Products.Length == 0) continue;

                var service = new List<Placed>();
                var anchorTask = group.Products[0];
                bool hasFood = anchorTask.HasFood;
                int count = group.Products.Length;

                // Give the first plate room on its right for the rest of the
                // service. Alternate small offsets if the initial group fails.
                var (shiftRight, shiftForward) = pass switch
                {
                    1 => (-20.0, 8.0),
                    2 => (-36.0, 20.0),
                    3 => (8.0, 16.0),
                    4 => (-48.0, 30.0),
                    5 => (-12.0, -12.0),
                    _ => (0.0, 0.0)
                };

                double anchorRight = anchorTask.TargetRight;
                double anchorForward = anchorTask.TargetForward;
                if (hasFood && group.Cutlery != null)
                    anchorRight -= count == 1 ? 8 : 14;

                // A single drink should not be shifted away from its customer.
                if (!hasFood && count == 1)
                    shiftRight = shiftForward = 0;

                if (!TryPlaceCompactTask(anchorTask, grid, service,
                    anchorRight + shiftRight, anchorForward + shiftForward,
                    flexible, null, null))
                {
                    complete = false;
                    break;
                }

                var anchor = service[0].Position;
                foreach (var task in group.Products.Skip(1))
                {
                    double targetRight = anchor.Right +
                        task.TargetRight - anchorTask.TargetRight;
                    double targetForward = anchor.Forward +
                        task.TargetForward - anchorTask.TargetForward;
                    double? minimumRight = null;

                    if (IsBeverage(task.Asset.Product))
                    {
                        if (hasFood)
                        {
                            // The drink belongs beside the food, not beyond a
                            // napkin which was reserved before the plate.
                            targetRight = Math.Max(targetRight, anchor.Right + 45);
                            targetForward += 10;
                            minimumRight = anchor.Right + (flexible ? 4 : 10);
                        }

                        var previousDrinks = service.Where(p =>
                            IsBeverage(p.Item.Product)).ToArray();
                        if (previousDrinks.Length > 0)
                        {
                            double lastRight = previousDrinks.Max(p => p.Position.Right);
                            if (!(flexible && count >= 3 && !hasFood))
                                targetRight = Math.Max(targetRight, lastRight + 28);

                            // In a crowded drinks-only group a second row is
                            // allowed, but never a different physical size.
                            if (flexible && count >= 3 && !hasFood && pass % 2 == 1
                                && previousDrinks.Length >= 2)
                            {
                                targetRight = anchor.Right +
                                    (previousDrinks.Length - 2) * 32;
                                targetForward = anchor.Forward + 44;
                            }
                        }
                    }

                    if (!TryPlaceCompactTask(task, grid, service,
                        targetRight, targetForward, flexible, anchor, minimumRight))
                    {
                        complete = false;
                        break;
                    }
                }

                if (!complete) break;

                if (group.Cutlery != null)
                {
                    // Place the napkin last, outside the food/drink group.
                    // Strict mode keeps it to the right of every placed item;
                    // flexible mode may move beside the main plate, but stays
                    // to the right of drinks when they are present.
                    double rightmost = service.Max(p => p.Position.Right);
                    double targetRight = rightmost + 44;
                    double targetForward = anchor.Forward - 16;
                    var drinks = service.Where(p =>
                        IsBeverage(p.Item.Product)).ToArray();
                    double minimumRight = flexible
                        ? (drinks.Length > 0
                            ? drinks.Max(p => p.Position.Right) + 4
                            : anchor.Right + 6)
                        : rightmost + 6;

                    if (!TryPlaceCompactTask(group.Cutlery, grid, service,
                        targetRight, targetForward, flexible, anchor, minimumRight))
                    {
                        complete = false;
                        break;
                    }
                }

                placed.AddRange(service);
            }

            if (!complete) continue;

            int c = placed.Count(p => p.Item.IsCutlery);
            int n = placed.Count - c;
            int covered = placed.Where(p => !p.Item.IsCutlery)
                .Select(p => p.Item.GuestSeatNumber).Distinct().Count();

            if (c == requiredCutlery && n == requiredProducts &&
                covered == requiredCovered)
            {
                return new Plan(placed, covered, c, n,
                    placed.Sum(p => p.Position.Score));
            }
        }

        // No partial compact plan may replace a proven dense plan.
        return null;
    }

    private static bool TryPlaceCompactTask(
        TaskSpec task, Occupancy grid, List<Placed> service,
        double targetRight, double targetForward, bool flexible,
        Position? anchor, double? minimumRight)
    {
        Position? chosen = null;
        double bestScore = double.PositiveInfinity;

        // All task positions are already valid against the static table and
        // character bounds. These limits only enforce service compactness.
        double rightTolerance = flexible ? 76 : 42;
        double forwardTolerance = flexible ? 74 : 42;
        double neighborLimit = flexible ? 126 : 92;

        foreach (var p in task.Positions)
        {
            if (minimumRight.HasValue && p.Right < minimumRight.Value)
                continue;

            double dr = Math.Abs(p.Right - targetRight);
            double df = Math.Abs(p.Forward - targetForward);
            if (dr > rightTolerance || df > forwardTolerance)
                continue;

            double nearest = 0;
            if (anchor != null)
            {
                // A group may extend along the edge, but should not scatter
                // individual pieces to far corners of an otherwise empty table.
                if (Math.Abs(p.Right - anchor.Right) > (flexible ? 210 : 165) ||
                    Math.Abs(p.Forward - anchor.Forward) > (flexible ? 135 : 100))
                    continue;

                nearest = double.PositiveInfinity;
                foreach (var serviceItem in service)
{
    double r = p.Right - serviceItem.Position.Right;
    double f = p.Forward - serviceItem.Position.Forward;
    nearest = Math.Min(nearest, Math.Sqrt(r * r + f * f));
}
                if (nearest > neighborLimit) continue;
            }

            double score = dr * 0.95 + df * 1.10 +
                p.OwnershipPenalty + nearest * 0.40;
            if (score >= bestScore) continue;
            if (!grid.CanPlace(task.Asset.Shape, p.X, p.Y)) continue;

            chosen = p;
            bestScore = score;
        }

        if (chosen == null) return false;
        grid.Add(task.Asset.Shape, chosen.X, chosen.Y);
        var item = CreateItem(task.Group, task.Asset,
            chosen.X * GridStep, chosen.Y * GridStep);
        service.Add(new Placed(task, chosen, item));
        return true;
    }

    // Fine-grid fallback, executed only when the normal layout is incomplete.
    // No resizing, no database modifications, no changes to normal layouts.
    private static Plan? TryDenseLayout(
        List<TaskSpec> cutleryTasks, List<TaskSpec> productTasks,
        HashSet<VisualSeat> occupiedSeats, IReadOnlyList<Rect> protectedAreas,
        VisualSeat[] seats, int requiredCovered, int requiredCutlery,
        int requiredProducts, Plan? baseline)
    {
        var blocked = new Occupancy(DenseGridStep);
        foreach (var area in protectedAreas) blocked.Block(area);

        // Rasterize at 2 scene units. Even with zero artificial padding,
        // occupied alpha cells may not overlap; each cell is conservative.
        var rasters = new Dictionary<string, Raster>();
        TaskSpec? Refine(TaskSpec task)
        {
            var asset = task.Asset;
            if (!rasters.TryGetValue(asset.Path, out var shape))
            {
                var created = CreateRaster(asset.Mask, asset.Width, asset.Height,
                    asset.ContactRatio, DenseGridStep, DenseHalfGap);
                if (created == null) return null;
                shape = created;
                rasters[asset.Path] = shape;
            }
            return CreateTask(task.Group, asset with { Shape = shape },
                task.Rank, task.TargetRight, task.TargetForward, task.HasFood,
                occupiedSeats, blocked, dense: true);
        }

        var cutlery = cutleryTasks.Select(Refine).OfType<TaskSpec>().ToArray();
        var products = productTasks.Select(Refine).OfType<TaskSpec>().ToArray();
        if (cutlery.Length != requiredCutlery || products.Length != requiredProducts)
            return null;

        Plan? best = baseline;
        int attempts = 0;
        // First reserve the outer-right napkins, then fit larger plates;
        // alternate beverage/dessert order and seat order in dense cases.
        int[] modes = { 3, 4, 0, 1, 2, 5, 6, 7 };
        int[] orders = { 1, 0, 2, 3 };
        foreach (int order in orders)
        foreach (int mode in modes)
        for (int rotation = 0; rotation < seats.Length; rotation++)
        {
            if (attempts++ >= DenseMaxPasses) return best;
            var grid = blocked.Copy();
            var placed = new List<Placed>();
            int SeatOrder(VisualSeat seat)
            {
                int index = Array.IndexOf(seats, seat);
                return (index - rotation + seats.Length) % seats.Length;
            }

            foreach (var task in cutlery.OrderBy(t => SeatOrder(t.Group.Seat)))
                PlaceDenseTask(task, grid, placed, mode);

            var sorted = products.OrderBy(t => DenseProductRank(t, order))
                .ThenBy(t => SeatOrder(t.Group.Seat)).ThenBy(t => t.Rank);
            foreach (var task in sorted)
                PlaceDenseTask(task, grid, placed, mode);

            int c = placed.Count(p => p.Item.IsCutlery);
            int n = placed.Count - c;
            int covered = placed.Where(p => !p.Item.IsCutlery)
                .Select(p => p.Item.GuestSeatNumber).Distinct().Count();
            var plan = new Plan(placed, covered, c, n,
                placed.Sum(p => p.Position.Score));
            if (best == null || IsBetter(plan, best)) best = plan;
            if (c == requiredCutlery && n == requiredProducts &&
                covered == requiredCovered) return plan;
        }
        return best;
    }

    private static int DenseProductRank(TaskSpec task, int order)
    {
        int category = Priority(task.Asset.Product!);
        // MC, ST, DS, BV. Vary which category gets scarce spaces first.
        return order switch
        {
            1 => category == 2 ? 3 : category == 3 ? 2 : category,
            2 => category == 1 ? 2 : category == 2 ? 1 : category,
            3 => category == 3 ? 1 : category == 1 ? 2 : category == 2 ? 3 : category,
            _ => category
        };
    }

    private static double DenseScore(TaskSpec task, Position p, int mode)
    {
        if (task.Asset.Product == null && mode != 0)
        {
            var (right, forward) = mode switch
            {
                1 => (32.0, -52.0),
                2 => (55.0, -55.0),
                3 => (80.0, -25.0),
                4 => (15.0, -45.0),
                5 => (50.0, 10.0),
                6 => (65.0, -5.0),
                7 => (0.0, -75.0),
                _ => (48.0, -35.0)
            };
            return Math.Abs(p.Right - right) * 0.85 +
                Math.Abs(p.Forward - forward) * 1.10 + p.OwnershipPenalty +
                Math.Max(0, -p.Right) * 2.5 + Math.Max(0, 0.70 - p.Edge) * 45;
        }
        if (task.Asset.Product == null) return p.Score;
        return p.Score - (mode % 4) * 35.0 * p.Edge +
            (mode >= 4 ? p.OwnershipPenalty * 0.4 : 0.0);
    }

    private static void PlaceDenseTask(TaskSpec task, Occupancy grid,
        List<Placed> placed, int mode)
    {
        Position? chosen = null;
        double bestScore = double.PositiveInfinity;
        foreach (var p in task.Positions)
        {
            double score = DenseScore(task, p, mode);
            if (score >= bestScore) continue;
            if (!grid.CanPlace(task.Asset.Shape, p.X, p.Y)) continue;
            chosen = p;
            bestScore = score;
        }
        if (chosen == null) return;
        grid.Add(task.Asset.Shape, chosen.X, chosen.Y);
        var item = CreateItem(task.Group, task.Asset,
            chosen.X * DenseGridStep, chosen.Y * DenseGridStep);
        placed.Add(new Placed(task, chosen, item));
    }

    private static bool IsBetter(Plan a, Plan b)
    {
        // Keep a physical product for as many guests as possible. Then prefer
        // complete service sets, more visible units, and natural positioning.
        if (a.CoveredGuests != b.CoveredGuests) return a.CoveredGuests > b.CoveredGuests;
        if (a.CutleryCount != b.CutleryCount) return a.CutleryCount > b.CutleryCount;
        if (a.ProductCount != b.ProductCount) return a.ProductCount > b.ProductCount;
        return a.Cost < b.Cost;
    }

    private static bool LeftSeat(VisualSeat seat) =>
        seat is VisualSeat.UpperLeft or VisualSeat.LowerLeft;

    private static bool UpperSeat(VisualSeat seat) =>
        seat is VisualSeat.UpperLeft or VisualSeat.UpperRight;

    private static TaskSpec CreateTask(GuestGroup group, AssetSpec asset, int rank,
        double targetRight, double targetForward, bool hasFood,
        HashSet<VisualSeat> occupiedSeats, Occupancy blocked, bool dense = false)
    {
        var geometry = TableSeatGeometry.GetGeometry(group.Seat);
        bool left = LeftSeat(group.Seat);
        bool upper = UpperSeat(group.Seat);
        bool cutlery = asset.Product == null;
        bool beverage = IsBeverage(asset.Product);

        bool horizontalNeighbor = occupiedSeats.Any(s =>
            LeftSeat(s) != left && UpperSeat(s) == upper);
        bool verticalNeighbor = occupiedSeats.Any(s =>
            LeftSeat(s) == left && UpperSeat(s) != upper);

        // Soft service boundaries: unused adjacent zones can be borrowed.
        double maxCrossX = horizontalNeighbor ? (dense ? 70 : 38) : 105;
        double maxCrossY = verticalNeighbor ? (dense ? 45 : 27) : 70;
        int step = dense ? DenseGridStep : GridStep;
        double surfaceLimit = dense ? DenseSurfaceLimit : 1.0;

        double det = geometry.Right.X * geometry.Forward.Y -
                     geometry.Right.Y * geometry.Forward.X;

        var positions = new List<Position>();
        int minX = (int)Math.Ceiling((CenterX - HalfWidth * surfaceLimit) / step);
        int maxX = (int)Math.Floor((CenterX + HalfWidth * surfaceLimit) / step);
        int minY = (int)Math.Ceiling((CenterY - HalfHeight * surfaceLimit) / step);
        int maxY = (int)Math.Floor((CenterY + HalfHeight * surfaceLimit) / step);

        for (int gy = minY; gy <= maxY; gy++)
        {
            double y = gy * step;
            double crossY = upper ? y - CenterY : CenterY - y;
            if (crossY > maxCrossY) continue;

            for (int gx = minX; gx <= maxX; gx++)
            {
                double x = gx * step;
                double crossX = left ? x - CenterX : CenterX - x;
                if (crossX > maxCrossX) continue;

                if (!InsideTable(asset, x, y, surfaceLimit)) continue;

                double dx = x - geometry.Origin.X;
                double dy = y - geometry.Origin.Y;
                double localRight = (dx * geometry.Forward.Y -
                    dy * geometry.Forward.X) / det;
                double localForward = (geometry.Right.X * dy -
                    geometry.Right.Y * dx) / det;

                // Never use the opposite customer's place as the first choice.
                double ownership = Math.Max(0, crossX) * (horizontalNeighbor ? 2.0 : 0.5)
                    + Math.Max(0, crossY) * (verticalNeighbor ? 2.4 : 0.6);

                double edge = Math.Abs(x - CenterX) / HalfWidth +
                              Math.Abs(y - CenterY) / HalfHeight;

                double score = Math.Abs(localRight - targetRight) * 0.85 +
                               Math.Abs(localForward - targetForward) * 1.10 +
                               ownership;

                if (cutlery)
                {
                    score += Math.Max(0, -localRight) * 2.5;
                    score += Math.Max(0, 0.70 - edge) * 45;
                }
                else
                {
                    score += Math.Max(0, localForward - targetForward) * 0.20;
                    score += Math.Max(0, 0.40 - edge) * 16;
                    if (beverage && hasFood)
                        score += Math.Max(0, -localRight) * 1.1;
                }

                if (!blocked.CanPlace(asset.Shape, gx, gy)) continue;

                positions.Add(new Position(gx, gy, localRight, localForward,
                    edge, ownership, score));
            }
        }

        if (!dense) positions.Sort((a, b) =>
        {
            int c = a.Score.CompareTo(b.Score);
            if (c != 0) return c;
            c = a.Y.CompareTo(b.Y);
            return c != 0 ? c : a.X.CompareTo(b.X);
        });

        return new TaskSpec(group, asset, rank, positions,
            targetRight, targetForward, hasFood);
    }

    private static double AlternativeCutleryScore(Position p, int mode)
    {
        var (right, forward) = mode switch
        {
            1 => (64.0, -10.0),
            2 => (26.0, -54.0),
            3 => (44.0, 8.0),
            _ => (48.0, -35.0)
        };

        return Math.Abs(p.Right - right) * 0.85 +
            Math.Abs(p.Forward - forward) * 1.10 +
            p.OwnershipPenalty +
            Math.Max(0, -p.Right) * 2.5 +
            Math.Max(0, 0.70 - p.Edge) * 45;
    }

    private static void PlaceTask(TaskSpec task, Occupancy grid,
        List<Placed> placed, int cutleryMode)
    {
        Position? chosen = null;
        if (task.Asset.Product != null || cutleryMode == 0)
        {
            foreach (var p in task.Positions)
            {
                if (!grid.CanPlace(task.Asset.Shape, p.X, p.Y)) continue;
                chosen = p;
                break;
            }
        }
        else
        {
            double bestScore = double.PositiveInfinity;
            foreach (var p in task.Positions)
            {
                double score = AlternativeCutleryScore(p, cutleryMode);
                if (score >= bestScore) continue;
                if (!grid.CanPlace(task.Asset.Shape, p.X, p.Y)) continue;
                bestScore = score;
                chosen = p;
            }
        }

        if (chosen == null) return;
        grid.Add(task.Asset.Shape, chosen.X, chosen.Y);

        var item = CreateItem(task.Group, task.Asset,
            chosen.X * GridStep, chosen.Y * GridStep);
        placed.Add(new Placed(task, chosen, item));
    }

    private static bool InsideTable(AssetSpec asset, double x, double y, double limit = 1.0)
    {
        if (asset.Product != null)
        {
            // The actual contact footprint must stay on the tabletop.
            // Tall food/drink silhouettes may project above that footprint.
            if (limit == 1.0)
                return TableSurfaceGeometry.ContainsEllipse(
                    x, y, asset.RadiusX, asset.RadiusY);

            double rx = asset.RadiusX / HalfWidth;
            double ry = asset.RadiusY / HalfHeight;
            return Math.Abs(x - CenterX) / HalfWidth +
                Math.Abs(y - CenterY) / HalfHeight +
                Math.Sqrt(rx * rx + ry * ry) <= limit;
        }

        // Use the whole real diamond, but do not place napkins on the hanging cloth.
        double nx = (x - CenterX) / HalfWidth;
        double ny = (y - CenterY) / HalfHeight;
        var s = asset.Shape.DiamondSupport;
        return  nx + ny + s[0] <= limit &&
                nx - ny + s[1] <= limit &&
               -nx + ny + s[2] <= limit &&
               -nx - ny + s[3] <= limit;
    }

    private static TableSceneItem CreateItem(
        GuestGroup group, AssetSpec asset, double x, double y)
    {
        var m = asset.Metrics;
        double cy = y - asset.Height * (asset.ContactRatio - 0.5);
        double left = x - m.VisibleCenterX * asset.Factor -
            (asset.Size - m.PixelWidth * asset.Factor) / 2;
        double top = cy - m.VisibleCenterY * asset.Factor -
            (asset.Size - m.PixelHeight * asset.Factor) / 2;

        return new TableSceneItem(
            group.GuestSeatNumber, group.Seat, asset.Product, asset.Path,
            asset.Size, left, top,
            new Rect(x - asset.Width / 2, cy - asset.Height / 2,
                asset.Width, asset.Height),
            x, y, asset.RadiusX, asset.RadiusY);
    }

    private static IReadOnlyList<Rect> GetProtectedAreas(TableCharacterLayout layout)
    {
        var areas = new List<Rect>();
        foreach (var a in layout.Assignments)
        {
            Rect area = a.VisualSeat switch
            {
                VisualSeat.UpperLeft => new Rect(185, 170, 170, 242),
                VisualSeat.UpperRight => new Rect(669, 170, 170, 242),
                VisualSeat.LowerLeft => new Rect(180, 388, 165, 260),
                VisualSeat.LowerRight => new Rect(679, 388, 165, 260),
                _ => Rect.Empty
            };
            if (!area.IsEmpty) areas.Add(area);
        }
        return areas;
    }
}

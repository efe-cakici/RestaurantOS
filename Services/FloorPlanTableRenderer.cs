using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;

namespace RestaurantOS.Services;

// Presentation-only renderer. No database, order or timer dependencies.
public sealed class FloorPlanTableRenderer
{
    private const string ClothPath = "Assets/FloorPlan/Tablecloths/FloorPlan_Tablecloth.png";
    private readonly Canvas _layer;
    private readonly Image _background;

    private readonly Dictionary<int, TableVisual> _tables = new();
    private bool _hasSnapshot;
    private Image? _railingOverlay;
    private static readonly TimeSpan FadeDuration = TimeSpan.FromSeconds(1);

    // Status is intentionally not part of the visual key: Preparing and Occupied
    // use the same scene, with the same session and the same guests.
    private sealed record VisualKey(long? SessionId, bool HasCloth, string Guests);

    private sealed class TableVisual
    {
        public Canvas Root { get; } = CreateLayer();
        public Canvas? Scene { get; set; }
        public VisualKey? Key { get; set; }
        public long Revision { get; set; }
        public bool WasCleaning { get; set; }
        public long? CleanerFinishAt { get; set; }
    }

    // Initial seated contact points in the original 1024 x 1024 character PNGs.
    // Use contact anchors, not transparent canvas centers, for positioning.
    private static readonly IReadOnlyDictionary<string, Point> CharacterAnchors =
        new Dictionary<string, Point>(StringComparer.Ordinal)
        {
            ["Male01"] = new(428, 610),
            ["Male02"] = new(600, 609),
            ["Male03"] = new(414, 654),
            ["Male04"] = new(619, 704),
            ["Female01"] = new(610, 685),
            ["Female02"] = new(429, 689),
            ["Female03"] = new(601, 602),
            ["Female04"] = new(431, 609)
        };

    public FloorPlanTableRenderer(Canvas layer, Image background)
    {
        _layer = layer;
        _background = background;
    }

    // All calls are on the WPF UI thread, through the existing refresh path.
    public void ApplySnapshots(IReadOnlyList<FloorPlanTableSnapshot> snapshots,
        long simulationSecond)
    {
        var byId = snapshots.ToDictionary(t => t.TableId);
        bool animate = _hasSnapshot;
        int depth = 0;

        foreach (var placement in FloorPlanTableLayout.Tables
                     .OrderBy(t => t.TableclothVisibleBounds.Bottom))
        {
            int zIndex = depth++;
            if (!byId.TryGetValue(placement.TableId, out var snapshot))
                continue;

            try
            {
                if (!_tables.TryGetValue(placement.TableId, out var visual))
                {
                    visual = new TableVisual();
                    Panel.SetZIndex(visual.Root, zIndex);
                    _layer.Children.Add(visual.Root);
                    _tables.Add(placement.TableId, visual);
                }

                bool showCustomers = snapshot.Status is
                    TableDetailState.Preparing or TableDetailState.Occupied;
                bool showCloth = showCustomers || snapshot.Status == TableDetailState.Cleaning;

                // Compute a cheap value signature before any bitmap or layout work.
                // Guest identities/positions are assigned by the existing Detail service.
                string guestKey = showCustomers
                    ? string.Join(";", snapshot.Guests.Select(g => $"{g.SeatNumber}:{g.Gender}"))
                    : string.Empty;
                var key = new VisualKey(showCloth ? snapshot.TableSessionId : null,
                    showCloth, guestKey);
                bool isCleaning = snapshot.Status == TableDetailState.Cleaning;
                if (visual.Key != key)
                {
                    IReadOnlyList<CharacterAssignment> assignments = showCustomers
                        ? CharacterAssignmentService.CreateLayout(snapshot.Guests.Select(
                            g => (g.SeatNumber, g.Gender))).Assignments
                        : Array.Empty<CharacterAssignment>();

                    // Keep the normal customer transition unchanged. A completed
                    // cleaning scene must not linger or fade a second time.
                    Canvas? scene = showCloth ? BuildTable(placement, assignments) : null;
                    bool leavingCleaning = visual.WasCleaning && !isCleaning;
                    if (leavingCleaning && scene != null)
                    {
                        // If a new session arrives before an Available refresh,
                        // discard the old cleaning composite before fading in.
                        SetScene(visual, new VisualKey(null, false, string.Empty), null, false);
                    }
                    SetScene(visual, key, scene,
                        animate && visual.Key != null && !(leavingCleaning && scene == null));
                }
                visual.WasCleaning = isCleaning;

                // Cleaning timing is independent of the stable customer/cloth key.
                if (isCleaning && snapshot.CleaningFinishesAtSimulationSecond is long finishAt)
                    UpdateCleaningVisual(visual, placement, finishAt, simulationSecond);
            }
            catch (Exception ex)
            {
                // Do not interrupt saving or kitchen progression for a visual error.
                // The unchanged key lets the next refresh retry.
                System.Diagnostics.Debug.WriteLine($"Floor plan table {placement.TableId}: {ex}");
            }
        }
        EnsureRailingOverlay();
        _hasSnapshot = true;
    }

    private void UpdateCleaningVisual(TableVisual visual, FloorPlanTablePlacement placement,
        long finishAt, long simulationSecond)
    {
        long remaining = finishAt - simulationSecond;
        if (remaining > 2 || visual.Scene == null || visual.CleanerFinishAt == finishAt)
            return;

        Canvas scene = visual.Scene;
        // A delayed refresh can cross the whole interval. Never replay expired work.
        if (remaining <= 0)
        {
            scene.BeginAnimation(UIElement.OpacityProperty, null);
            scene.Opacity = 0;
            visual.CleanerFinishAt = finishAt;
            return;
        }

        // The old populated composite may still be fading after a delayed tick.
        // It must not obscure the cleaner during the final two seconds.
        visual.Revision++;
        foreach (var old in visual.Root.Children.OfType<Canvas>().Where(c => c != scene).ToArray())
        {
            StopSceneAnimations(old);
            visual.Root.Children.Remove(old);
        }
        scene.BeginAnimation(UIElement.OpacityProperty, null);
        scene.Opacity = 1;

        Image? cleaner = FloorPlanCleanerLayout.Tables.TryGetValue(placement.TableId, out var cleanerPlacement)
            ? AddCleaner(scene, cleanerPlacement) : null;

        // At T-2 fade the cleaner alone in. At T-1 fade the entire composite
        // (cloth and cleaner) out together. Schedule both on WPF's animation clock
        // once, not on every SQL refresh; no additional simulation timer.
        if (remaining == 2 && cleaner != null)
        {
            cleaner.Opacity = 1;
            cleaner.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, new Duration(FadeDuration))
                { FillBehavior = FillBehavior.Stop }, HandoffBehavior.SnapshotAndReplace);
        }

        var duration = TimeSpan.FromSeconds(remaining);
        var fade = new DoubleAnimationUsingKeyFrames
        {
            Duration = new Duration(duration),
            FillBehavior = FillBehavior.HoldEnd
        };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        if (remaining == 2)
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(FadeDuration)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(duration)));
        scene.BeginAnimation(UIElement.OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
        visual.CleanerFinishAt = finishAt;
    }

    private static Image? AddCleaner(Canvas layer, FloorPlanCleanerPlacement placement)
    {
        var bitmap = VisualAssetService.GetImage(placement.AssetPath);
        var metrics = VisualAssetMetricsService.GetMetrics(placement.AssetPath);
        if (bitmap == null || metrics == null || !metrics.HasVisiblePixels)
            return null;
        double scale = placement.VisibleHeight / metrics.VisibleHeight;
        double ax = placement.SourceClothContact.X * metrics.PixelWidth / 1024.0;
        double ay = placement.SourceClothContact.Y * metrics.PixelHeight / 1024.0;
        double left = placement.ClothContact.X - ax * scale;
        double top = placement.ClothContact.Y - ay * scale;
        double width = metrics.PixelWidth * scale;
        double height = metrics.PixelHeight * scale;
        var image = AddImage(layer, bitmap, left, top, width, height, 3);

        // Cleaner-only occlusion: reveal the original narrow railing pixels,
        // without redrawing broad background patches over the cloth or customers.
        // Geometry is in the fixed 1600 x 900 scene, translated into image space.
        if (placement.TableId is 8 or 10 or 12)
        {
            var rail = Geometry.Parse(CleanerRailingClip).Clone();
            rail.Transform = new TranslateTransform(-left, -top);
            var clip = new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(new Rect(0, 0, width, height)), rail);
            if (clip.CanFreeze) clip.Freeze();
            image.Clip = clip;
        }
        return image;
    }

    // Narrow rail segments/posts measured on the supplied base image. Only
    // the cleaner image is clipped; the approved global mask stays unchanged.
    private const string CleanerRailingClip = "F1 " +
        "M 290,426 L 970,299 L 970,303 L 290,430 Z " +
        "M 290,472 L 970,345 L 970,349 L 290,476 Z " +
        "M 367,412 L 372,412 L 372,460 L 367,460 Z " +
        "M 513,385 L 518,385 L 518,432 L 513,432 Z " +
        "M 803,330 L 808,330 L 808,377 L 803,377 Z ";

    private static void StopSceneAnimations(Canvas scene)
    {
        scene.BeginAnimation(UIElement.OpacityProperty, null);
        foreach (var image in scene.Children.OfType<Image>())
            image.BeginAnimation(UIElement.OpacityProperty, null);
    }

    // Hidden pages keep no running animation or stale scene. On return the first
    // snapshot is drawn immediately, without replaying transitions missed off-screen.
    public void Suspend()
    {
        if (!_hasSnapshot && _tables.Count == 0)
            return;
        foreach (var visual in _tables.Values)
        {
            visual.Revision++;
            foreach (var child in visual.Root.Children.OfType<Canvas>())
                StopSceneAnimations(child);
            visual.Root.Children.Clear();
            visual.Scene = null;
        }
        _layer.Children.Clear();
        _railingOverlay = null;
        _tables.Clear();
        _hasSnapshot = false;
    }

    private static Canvas CreateLayer() => new()
    {
        Width = 1600,
        Height = 900,
        IsHitTestVisible = false
    };

    private static void SetScene(TableVisual visual, VisualKey key, Canvas? next, bool animate)
    {
        Canvas? previous = visual.Scene;
        double previousOpacity = previous?.Opacity ?? 0;
        long revision = ++visual.Revision;

        // Invalidate previous completion callbacks before removing their clocks.
        foreach (var child in visual.Root.Children.OfType<Canvas>())
            StopSceneAnimations(child);
        visual.Root.Children.Clear();
        visual.Scene = next;
        visual.Key = key;
        visual.CleanerFinishAt = null;

        if (next != null)
            visual.Root.Children.Add(next);
        if (!animate)
            return;

        if (previous != null)
        {
            // Crossfade the old populated composite over the new cloth-only scene.
            // This keeps the cloth and the approved occlusion masks visually coherent
            // as guests fade. For Available, the existing background is the target.
            visual.Root.Children.Add(previous);
            Fade(previous, previousOpacity, 0, () =>
            {
                if (visual.Revision == revision)
                    visual.Root.Children.Remove(previous);
            });
        }
        else if (next != null)
        {
            // The complete composed table fades in together (cloth and guests).
            Fade(next, 0, 1, () => { });
        }
    }

    private static void Fade(Canvas element, double from, double to, Action completed)
    {
        element.Opacity = to;
        var animation = new DoubleAnimation(from, to, new Duration(FadeDuration))
        {
            FillBehavior = FillBehavior.Stop
        };
        animation.Completed += (_, _) => completed();
        element.BeginAnimation(UIElement.OpacityProperty, animation,
            HandoffBehavior.SnapshotAndReplace);
    }

    private Canvas BuildTable(FloorPlanTablePlacement placement,
        IReadOnlyList<CharacterAssignment> assignments)
    {
        var tableLayer = CreateLayer();

        foreach (var assignment in assignments.Where(a => IsBackSeat(a.VisualSeat)))
            AddCustomer(tableLayer, placement, assignment, 0);

        // Provisional occlusion clips use the existing background source, not a new background.
        if (assignments.Count > 0)
            AddBackgroundMask(tableLayer, placement.TableSurfaceMask, 1);

        AddCloth(tableLayer, placement.TableclothVisibleBounds);

        foreach (var assignment in assignments.Where(a => !IsBackSeat(a.VisualSeat)))
            AddCustomer(tableLayer, placement, assignment, 3);

        // Chair backs only occlude customers, not the cloth-only preview.
        // The masks follow the real chair backs rather than the tabletop.
        if (assignments.Count > 0)
            AddBackgroundMask(tableLayer, placement.ForegroundMask, 4);

        // Railing is drawn once above every table, outside all fading scenes.
        return tableLayer;
    }

    // Original visible rail segments in the 1600 x 900 scene. The gaps at
    // Tables 10 and 12 already exist in the background (chair occlusion).
    // Do not restore broad background rectangles over the customers.
    private const string GlobalRailingClip = "F1 " +
        // Table 08: corner, upper/lower rails and posts.
        "M 232,402 L 295,424 L 380,408 L 380,415 L 295,432 L 232,410 Z " +
        "M 232,447 L 295,470 L 380,454 L 380,463 L 295,479 L 232,456 Z " +
        "M 254,415 L 260,415 L 260,466 L 254,466 Z " +
        "M 290,427 L 300,427 L 300,478 L 290,478 Z " +
        "M 365,411 L 375,411 L 375,464 L 365,464 Z " +
        // Table 10: restore only the existing rail on either side of the chair.
        "M 495,386 L 522,380 L 522,387 L 495,393 Z " +
        "M 568,373 L 655,357 L 655,364 L 568,380 Z " +
        "M 510,384 L 520,384 L 520,436 L 510,436 Z " +
        "M 582,371 L 592,371 L 592,421 L 582,421 Z " +
        "M 495,432 L 655,400 L 655,409 L 495,440 Z " +
        // Table 12: the long original gap behind the chairs stays unchanged.
        "M 670,354 L 718,344 L 718,351 L 670,361 Z " +
        "M 821,327 L 850,321 L 850,328 L 821,334 Z " +
        "M 727,339 L 737,339 L 737,394 L 727,394 Z " +
        "M 802,344 L 811,344 L 811,380 L 802,380 Z " +
        "M 670,398 L 850,364 L 850,372 L 670,406 Z";

    private void EnsureRailingOverlay()
    {
        if (_railingOverlay != null || _background.Source == null)
            return;

        var clip = Geometry.Parse(GlobalRailingClip);
        if (clip.CanFreeze) clip.Freeze();
        _railingOverlay = AddImage(_layer, _background.Source,
            0, 0, 1600, 900, 100);
        _railingOverlay.Clip = clip;
    }

    private static bool IsBackSeat(VisualSeat seat) =>
        seat is VisualSeat.UpperLeft or VisualSeat.UpperRight;

    private static void AddCloth(Canvas layer, Rect bounds)
    {
        var bitmap = VisualAssetService.GetImage(ClothPath);
        var metrics = VisualAssetMetricsService.GetMetrics(ClothPath);
        if (bitmap == null || metrics == null || !metrics.HasVisiblePixels)
            return;

        double sx = bounds.Width / metrics.VisibleWidth;
        double sy = bounds.Height / metrics.VisibleHeight;
        AddImage(layer, bitmap,
            bounds.X - metrics.VisibleBounds.X * sx,
            bounds.Y - metrics.VisibleBounds.Y * sy,
            metrics.PixelWidth * sx, metrics.PixelHeight * sy, 2);
    }

    private static void AddCustomer(Canvas layer, FloorPlanTablePlacement placement,
        CharacterAssignment assignment, int zIndex)
    {
        if (!placement.Seats.TryGetValue(assignment.VisualSeat, out var seat) ||
            !CharacterAnchors.TryGetValue(assignment.CharacterId, out var anchor))
            return;

        string path = $"Assets/FloorPlan/Customers/{assignment.CharacterId}.png";
        var bitmap = VisualAssetService.GetImage(path);
        var metrics = VisualAssetMetricsService.GetMetrics(path);
        if (bitmap == null || metrics == null || !metrics.HasVisiblePixels)
            return;

        double scale = seat.VisibleHeight / metrics.VisibleHeight;
        // Preserve character proportions, even if a later source PNG is resized.
        double anchorX = anchor.X * metrics.PixelWidth / 1024.0;
        double anchorY = anchor.Y * metrics.PixelHeight / 1024.0;
        AddImage(layer, bitmap,
            seat.SeatAnchor.X - anchorX * scale,
            seat.SeatAnchor.Y - anchorY * scale,
            metrics.PixelWidth * scale, metrics.PixelHeight * scale, zIndex);
    }

    private void AddBackgroundMask(Canvas layer, string data, int zIndex)
    {
        if (_background.Source == null || string.IsNullOrWhiteSpace(data))
            return;
        var clip = Geometry.Parse(data);
        if (clip.CanFreeze) clip.Freeze();
        var image = AddImage(layer, _background.Source, 0, 0, 1600, 900, zIndex);
        image.Clip = clip;
    }

    private static Image AddImage(Canvas layer, ImageSource source,
        double left, double top, double width, double height, int zIndex)
    {
        var image = new Image
        {
            Source = source,
            Width = width, Height = height,
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        Canvas.SetLeft(image, left);
        Canvas.SetTop(image, top);
        Panel.SetZIndex(image, zIndex);
        layer.Children.Add(image);
        return image;
    }
}

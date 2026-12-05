using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RestaurantOS.Services;
using RestaurantOS.ViewModels;
using System.Windows.Shapes;
using System.Windows.Media.Effects;
using System.Globalization;


namespace RestaurantOS.Views;

public partial class TableDetailView : UserControl
{
    private readonly TableDetailViewModel _viewModel =
        new();

    private TableCharacterLayout? _characterLayout;
    private sealed record GuestOverlayLayout(
    double InfoLeft,
    double InfoTop,
    Point StartPoint,
    Point MidPoint,
    Point EndPoint
);

private static GuestOverlayLayout GetGuestOverlayLayout(
    VisualSeat seat)
{
    return seat switch
    {
        VisualSeat.UpperLeft => new GuestOverlayLayout(
            InfoLeft: -32,
            InfoTop: 150,
            StartPoint: new Point(228, 210),
            MidPoint: new Point(205, 210),
            EndPoint: new Point(166, 162)),

        VisualSeat.UpperRight => new GuestOverlayLayout(
            InfoLeft: 866,
            InfoTop: 150,
            StartPoint: new Point(796, 210),
            MidPoint: new Point(819, 210),
            EndPoint: new Point(858, 162)),

        VisualSeat.LowerLeft => new GuestOverlayLayout(
            InfoLeft: -32,
            InfoTop: 500,
            StartPoint: new Point(220, 440),
            MidPoint: new Point(200, 440),
            EndPoint: new Point(166, 512)),

        VisualSeat.LowerRight => new GuestOverlayLayout(
            InfoLeft: 866,
            InfoTop: 500,
            StartPoint: new Point(804, 440),
            MidPoint: new Point(824, 440),
            EndPoint: new Point(858, 512)),

        _ => throw new ArgumentOutOfRangeException(
            nameof(seat))
    };
}
private void DrawGuestConnectorLine(
    GuestOverlayLayout overlay,
    Brush stroke)
{
    var line = new Polyline
    {
        Stroke = stroke,

        StrokeThickness = 1.15,

        StrokeDashArray = new DoubleCollection
        {
            2.5, 3.5
        },

        StrokeLineJoin = PenLineJoin.Round,

        StrokeDashCap = PenLineCap.Round,

        Opacity = 0.70,

        IsHitTestVisible = false
    };

    line.Points.Add(overlay.StartPoint);
    line.Points.Add(overlay.MidPoint);
    line.Points.Add(overlay.EndPoint);

    Panel.SetZIndex(line, 2500);

    TableLabelLayer.Children.Add(line);
}
  private void DrawGuestInfoBubbles(
    TableDetailSnapshot snapshot)
{
    TableLabelLayer.Children.Clear();

    if (snapshot.Status != TableDetailState.Preparing &&
        snapshot.Status != TableDetailState.Occupied)
    {
        return;
    }

    if (_characterLayout == null)
        return;

    var primaryBrush = new SolidColorBrush(
        Color.FromRgb(244, 238, 234));

    var secondaryBrush = new SolidColorBrush(
        Color.FromRgb(185, 170, 160));

    var accentBrush = new SolidColorBrush(
        Color.FromRgb(222, 172, 125));

    var lineBrush = new SolidColorBrush(
        Color.FromRgb(216, 170, 122));

    foreach (var assignment in _characterLayout.Assignments)
    {
        var guest = snapshot.Guests.FirstOrDefault(
            g => g.SeatNumber == assignment.GuestSeatNumber);

        if (guest == null)
            continue;

        var products = guest.Products
            .Where(p => p.Quantity > 0)
            .GroupBy(p => p.ItemName)
            .Select(g => new
            {
                Name = g.Key,
                Quantity = g.Sum(x => x.Quantity)
            })
            .ToList();

        if (products.Count == 0)
            continue;

        var overlay = GetGuestOverlayLayout(
            assignment.VisualSeat);

        DrawGuestConnectorLine(
            overlay,
            lineBrush);

        long totalPriceCents =
            guest.Products.Sum(p => p.LineTotalCents);

        var content = new StackPanel
        {
           Width = 190,
            Orientation = Orientation.Vertical,
            IsHitTestVisible = false,
            Effect = new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 10,
                ShadowDepth = 1,
                Direction = 270,
                Opacity = 0.45
            }
        };

        var header = new TextBlock
        {
            Text = $"Guest {guest.SeatNumber:00}",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = primaryBrush,
            Margin = new Thickness(0, 0, 0, 12)
        };

        content.Children.Add(header);

        foreach (var product in products)
        {
            var row = new Grid
            {
                Margin = new Thickness(0, 0, 0, 6)
            };

            row.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = GridLength.Auto
                });

            row.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = new GridLength(1, GridUnitType.Star)
                });

            row.ColumnDefinitions.Add(
                new ColumnDefinition
                {
                    Width = GridLength.Auto
                });

            var bullet = new TextBlock
            {
                Text = "\u2022",
                FontSize = 13,
                Foreground = accentBrush,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(bullet, 0);

            var name = new TextBlock
            {
                Text = product.Name,
                FontSize = 13.5,
                Foreground = primaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(name, 1);

            var quantity = new TextBlock
            {
                Text = $"\u00D7{product.Quantity}",
                FontSize = 13,
                Foreground = secondaryBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(quantity, 2);

            row.Children.Add(bullet);
            row.Children.Add(name);
            row.Children.Add(quantity);

            content.Children.Add(row);
        }

        var total = new TextBlock
        {
            Text = "$" + (totalPriceCents / 100m).ToString(
                "F2",
                CultureInfo.InvariantCulture),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = accentBrush,
            Margin = new Thickness(0, 10, 0, 0)
        };

        content.Children.Add(total);

        Canvas.SetLeft(content, overlay.InfoLeft);
        Canvas.SetTop(content, overlay.InfoTop);

        Panel.SetZIndex(content, 3000);

        TableLabelLayer.Children.Add(content);
    }
}
    private void DrawContactShadow(
    TableSceneItem item)
{
    double width = Math.Max(
        4,
        item.RadiusX * 2.25);

    double height = Math.Max(
        3,
        item.RadiusY * 2.40);

    var brush = new RadialGradientBrush
    {
        GradientStops =
            new GradientStopCollection
            {
                new GradientStop(
                    Color.FromArgb(
                        105, 28, 8, 15),
                    0.0),

                new GradientStop(
                    Color.FromArgb(
                        65, 28, 8, 15),
                    0.45),

                new GradientStop(
                    Color.FromArgb(
                        24, 28, 8, 15),
                    0.75),

                new GradientStop(
                    Color.FromArgb(
                        0, 28, 8, 15),
                    1.0)
            }
    };

    var shadow = new Ellipse
    {
        Width = width,

        Height = height,

        Fill = brush,

        IsHitTestVisible = false
    };

    Canvas.SetLeft(
        shadow,
        item.ContactX - width / 2 + 1);

    Canvas.SetTop(
        shadow,
        item.ContactY - height / 2 + 2);

    Panel.SetZIndex(shadow, 0);

    TableFoodLayer.Children.Add(shadow);
}
    private void DrawCutlery(
    TableDetailSnapshot snapshot)
{
    if (snapshot.Status == TableDetailState.Available)
        return;

    if (_characterLayout == null)
        return;

    foreach (var assignment
             in _characterLayout.Assignments)
    {
        var placement =
            TableCutleryService.GetPlacement(
                assignment.VisualSeat);

        if (placement == null)
            continue;

        var source =
            VisualAssetService.GetImage(
                placement.ImagePath);

        var metrics =
            VisualAssetMetricsService.GetMetrics(
                placement.ImagePath);

        if (source == null ||
            metrics == null ||
            !metrics.HasVisiblePixels)
        {
            continue;
        }

        var image = new Image
        {
            Source = source,

            Width = placement.Size,
            Height = placement.Size,

            Stretch = Stretch.Uniform,

            IsHitTestVisible = false
        };

        RenderOptions.SetBitmapScalingMode(
            image,
            BitmapScalingMode.HighQuality);

        double sourceSize = Math.Max(
            metrics.PixelWidth,
            metrics.PixelHeight);

        double scale =
            placement.Size / sourceSize;

        double left =
            placement.X - placement.Size / 2;

        double top =
            placement.Y - placement.Size / 2;

        left +=
            (metrics.PixelWidth / 2.0 -
             metrics.VisibleCenterX)
            * scale;

        top +=
            (metrics.PixelHeight / 2.0 -
             metrics.VisibleCenterY)
            * scale;

        Canvas.SetLeft(image, left);
        Canvas.SetTop(image, top);

        Panel.SetZIndex(
            image,
            (int)Math.Round(placement.Y));

        TableFoodLayer.Children.Add(image);
    }
}
private void DrawTableSurfacePreview()
{
    TableLabelLayer.Children.Clear();

    var boundary =
        TableSurfaceGeometry.GetBoundary();

    var polygon = new Polygon
    {
        Stroke = new SolidColorBrush(
            Color.FromRgb(138, 199, 163)),

        StrokeThickness = 2,

        StrokeDashArray =
            new DoubleCollection { 6, 4 },

        Fill = new SolidColorBrush(
            Color.FromArgb(18, 138, 199, 163)),

        IsHitTestVisible = false
    };

    foreach (var point in boundary)
    {
        polygon.Points.Add(
            new Point(point.X, point.Y));
    }

    TableLabelLayer.Children.Add(polygon);

    foreach (var point in boundary)
    {
        var marker = new Ellipse
        {
            Width = 7,
            Height = 7,

            Fill = Brushes.LightGreen,

            IsHitTestVisible = false
        };

        Canvas.SetLeft(marker, point.X - 3.5);
        Canvas.SetTop(marker, point.Y - 3.5);

        TableLabelLayer.Children.Add(marker);
    }
}
    private void DrawSeatDirectionPreview()
{
    TableLabelLayer.Children.Clear();

    void DrawDirection(
        FoodAnchor start,
        FoodAnchor end,
        Brush brush,
        string label)
    {
        var line = new Line
        {
            X1 = start.X,
            Y1 = start.Y,

            X2 = end.X,
            Y2 = end.Y,

            Stroke = brush,
            StrokeThickness = 2.5,

            IsHitTestVisible = false
        };

        TableLabelLayer.Children.Add(line);

        var marker = new Ellipse
        {
            Width = 7,
            Height = 7,

            Fill = brush,

            IsHitTestVisible = false
        };

        Canvas.SetLeft(marker, end.X - 3.5);
        Canvas.SetTop(marker, end.Y - 3.5);

        TableLabelLayer.Children.Add(marker);

        var text = new TextBlock
        {
            Text = label,

            FontSize = 13,
            FontWeight = FontWeights.SemiBold,

            Foreground = brush,
            IsHitTestVisible = false
        };

        Canvas.SetLeft(text, end.X + 5);
        Canvas.SetTop(text, end.Y - 9);

        TableLabelLayer.Children.Add(text);
    }

    foreach (VisualSeat seat in
             Enum.GetValues<VisualSeat>())
    {
        var geometry =
            TableSeatGeometry.GetGeometry(seat);

        var origin = geometry.Origin;

        var rightPoint =
            geometry.ToScene(65, 0);

        var forwardPoint =
            geometry.ToScene(0, 65);

        var rightBrush =
            new SolidColorBrush(
                Color.FromRgb(230, 192, 120));

        var forwardBrush =
            new SolidColorBrush(
                Color.FromRgb(138, 199, 163));

        DrawDirection(
            origin,
            rightPoint,
            rightBrush,
            "R");

        DrawDirection(
            origin,
            forwardPoint,
            forwardBrush,
            "F");
    }
}

    private void DrawServiceZonePreview()
{
    TableLabelLayer.Children.Clear();

    foreach (VisualSeat seat in
             Enum.GetValues<VisualSeat>())
    {
        var zone =
            TableDetailLayout.GetServiceZone(seat);

        bool isUpper =
            seat is VisualSeat.UpperLeft
                 or VisualSeat.UpperRight;

        Color color = isUpper
            ? Color.FromRgb(230, 192, 120)
            : Color.FromRgb(150, 181, 213);

        var polygon = new Polygon
        {
            Stroke = new SolidColorBrush(color),

            StrokeThickness = 2,

            StrokeDashArray =
                new DoubleCollection { 5, 4 },

            Fill = new SolidColorBrush(
                Color.FromArgb(
                    35, color.R, color.G, color.B)),

            IsHitTestVisible = false
        };

        foreach (var point in zone)
        {
            polygon.Points.Add(
                new Point(point.X, point.Y));
        }

        TableLabelLayer.Children.Add(polygon);

        double centerX = zone.Average(p => p.X);
        double centerY = zone.Average(p => p.Y);

        var label = new TextBlock
        {
            Text = seat.ToString(),
            Width = 130,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center,
            IsHitTestVisible = false
        };

        Canvas.SetLeft(label, centerX - 65);
        Canvas.SetTop(label, centerY - 9);

        TableLabelLayer.Children.Add(label);
    }
}
    private void UpdateTablecloth(TableDetailSnapshot snapshot)
{
    if (snapshot.Status == TableDetailState.Available ||
        _currentBaseImagePath == null)
    {
        TableclothImage.Source = null;
        TableclothImage.Visibility = Visibility.Collapsed;

        return;
    }

    bool customersPresent =
        snapshot.Status == TableDetailState.Preparing ||
        snapshot.Status == TableDetailState.Occupied;

    bool protectLowerLeft =
        customersPresent &&
        _characterLayout?.Assignments.Any(a =>
            a.VisualSeat == VisualSeat.LowerLeft) == true;

    bool protectLowerRight =
        customersPresent &&
        _characterLayout?.Assignments.Any(a =>
            a.VisualSeat == VisualSeat.LowerRight) == true;

    TableclothImage.Source =
        TableclothService.GetOverlay(
            _currentBaseImagePath,
            protectLowerLeft,
            protectLowerRight);

    TableclothImage.Visibility =
        TableclothImage.Source != null
            ? Visibility.Visible
            : Visibility.Collapsed;
}

    private string? _currentBaseImagePath;

    public event EventHandler? CloseRequested;
    public event EventHandler? NewOrderRequested;

    public TableDetailSnapshot? CurrentSnapshot { get; private set; }

    public TableDetailView()
{
    InitializeComponent();

    DataContext = _viewModel;

    
}

    public void ShowTable(TableDetailSnapshot snapshot)
    {
        UpdateTable(snapshot);
    }

public void UpdateTable(
    TableDetailSnapshot snapshot)
{
    var previous = CurrentSnapshot;
    bool sameTable = previous != null && previous.TableId == snapshot.TableId;
    bool rosterChanged = !sameTable || !SameGuestRoster(previous!, snapshot);
    bool orderChanged = previous == null || rosterChanged ||
        previous.TableSessionId != snapshot.TableSessionId ||
        previous.OrderId != snapshot.OrderId || !SameGuestProducts(previous, snapshot);

    bool customersPresent = HasCustomers(snapshot.Status);
    bool hadCustomers = sameTable && HasCustomers(previous!.Status);
    bool hasService = snapshot.Status != TableDetailState.Available;
    bool hadService = sameTable && previous!.Status != TableDetailState.Available;
    bool showFood = ShowsFood(snapshot.Status);
    bool showedFood = sameTable && ShowsFood(previous!.Status);

    // No per-second redraws. Each layer is invalidated by its own inputs.
    bool sceneChanged = rosterChanged || customersPresent != hadCustomers;
    if (sceneChanged)
        UpdateTableScene(snapshot);

    if (sceneChanged || hasService != hadService)
        UpdateTablecloth(snapshot);

    if (orderChanged || hasService != hadService || showFood != showedFood)
        DrawFoodProducts(snapshot);

    if (orderChanged || customersPresent != hadCustomers)
        DrawGuestInfoBubbles(snapshot);

    _viewModel.Update(snapshot);
    DetailNewOrderButton.Visibility = snapshot.Status == TableDetailState.Available
        ? Visibility.Visible : Visibility.Collapsed;
    CurrentSnapshot = snapshot;
}
    private static bool HasCustomers(TableDetailState status) =>
        status is TableDetailState.Preparing or TableDetailState.Occupied;

    private static bool ShowsFood(TableDetailState status) =>
        status is TableDetailState.Occupied or TableDetailState.Cleaning;

    private static bool SameGuestRoster(TableDetailSnapshot first, TableDetailSnapshot second) =>
        first.Guests.OrderBy(g => g.SeatNumber).Select(g => (g.SeatNumber, g.Gender))
            .SequenceEqual(second.Guests.OrderBy(g => g.SeatNumber).Select(g => (g.SeatNumber, g.Gender)));

    private static bool SameGuestProducts(TableDetailSnapshot first, TableDetailSnapshot second)
    {
        var a = first.Guests.OrderBy(g => g.SeatNumber).ToArray();
        var b = second.Guests.OrderBy(g => g.SeatNumber).ToArray();
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].SeatNumber != b[i].SeatNumber ||
                !a[i].Products.OrderBy(p => p.OrderItemId)
                    .SequenceEqual(b[i].Products.OrderBy(p => p.OrderItemId)))
                return false;
        }
        return true;
    }

    private void UpdateTableScene(
        TableDetailSnapshot snapshot)
    {
        _characterLayout =
            CharacterAssignmentService.CreateLayout(
                snapshot.Guests.Select(guest => (
                    SeatNumber: guest.SeatNumber,
                    Gender: guest.Gender
                )));

        string imagePath;

        switch (snapshot.Status)
        {
            case TableDetailState.Preparing:
            case TableDetailState.Occupied:

                imagePath = _characterLayout.BaseImagePath;

                break;

            default:

                imagePath =
                    CharacterAssignmentService
                        .GetBaseImagePath(0, 0);

                break;
        }

        if (_currentBaseImagePath == imagePath &&
            BaseTableImage.Source != null)
        {
            return;
        }

        BaseTableImage.Source =
            VisualAssetService.GetImage(imagePath);

        _currentBaseImagePath = imagePath;
    }

  private void DrawFoodProducts(
    TableDetailSnapshot snapshot)
{
    TableFoodLayer.Children.Clear();

    if (snapshot.Status ==
        TableDetailState.Available)
    {
        return;
    }

    if (_characterLayout == null)
        return;

    var layout =
        TableSceneLayoutService.Build(
            snapshot,
            _characterLayout);

    bool showFood =
        snapshot.Status ==
            TableDetailState.Occupied ||
        snapshot.Status ==
            TableDetailState.Cleaning;

    var visibleItems = layout.Items
        .Where(item =>
            item.IsCutlery || showFood)
        .OrderBy(item => item.ContactY)
        .ToArray();

    // Draw all contact shadows first.
    foreach (var item in visibleItems)
    {
        if (item.IsCutlery)
            continue;

        DrawContactShadow(item);
    }

    // Draw actual food and cutlery images.
    foreach (var item in visibleItems)
    {
        var source =
            VisualAssetService.GetImage(
                item.ImagePath);

        if (source == null)
            continue;

        var image = new Image
        {
            Source = source,

            Width = item.Size,
            Height = item.Size,

            Stretch = Stretch.Uniform,

            IsHitTestVisible = false
        };

        RenderOptions.SetBitmapScalingMode(
            image,
            BitmapScalingMode.HighQuality);

        Canvas.SetLeft(
            image,
            item.Left);

        Canvas.SetTop(
            image,
            item.Top);

        if (item.IsCutlery)
        {
            image.Effect =
                new System.Windows.Media.Effects
                    .DropShadowEffect
                {
                    Color = Color.FromRgb(
                        30, 9, 15),

                    BlurRadius = 5,

                    ShadowDepth = 1.5,

                    Direction = 270,

                    Opacity = 0.28
                };
        }

        Panel.SetZIndex(
            image,
            1000 +
            (int)Math.Round(item.ContactY));

        TableFoodLayer.Children.Add(image);
    }

    if (showFood)
    {
        foreach (var hidden in
                 layout.HiddenProducts)
        {
            if (hidden.Value <= 0)
                continue;

            System.Diagnostics.Debug.WriteLine(
                $"Guest {hidden.Key}: " +
                $"{hidden.Value} additional " +
                "product lines not displayed.");
        }
    }
}

    public void ClearTable()
    {
        CurrentSnapshot = null;
        DetailNewOrderButton.Visibility = Visibility.Collapsed;
        _viewModel.Clear();

        _characterLayout = null;
        _currentBaseImagePath = null;

        BaseTableImage.Source = null;
        TableclothImage.Source = null;
TableclothImage.Visibility = Visibility.Collapsed;

        TableFoodLayer.Children.Clear();
        TableLabelLayer.Children.Clear();
    }

    private void NewOrderButton_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentSnapshot?.Status == TableDetailState.Available)
            NewOrderRequested?.Invoke(this, EventArgs.Empty);
    }

    private void CloseButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        CloseRequested?.Invoke(
            this,
            EventArgs.Empty);
    }
}
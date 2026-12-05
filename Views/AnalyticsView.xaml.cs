using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using RestaurantOS.Models;
using RestaurantOS.Services;
using System.Windows.Media.Animation;

namespace RestaurantOS.Views;

public partial class AnalyticsView : UserControl
{
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");
    private static readonly Brush Gold = BrushFrom("#F3B45B");
    private static readonly Brush Dot = BrushFrom("#FFE6B3");
    private static readonly Brush GridLine = BrushFrom("#463126");
    private static readonly Brush Axis = BrushFrom("#95765D");
    private static readonly Brush LabelBrush = BrushFrom("#D5BDA8");
    private readonly AnalyticsService _service = new();
    private readonly Stopwatch _refreshClock = Stopwatch.StartNew();
    private long _lastRefreshMs = -3000;
    private bool _refreshing;
    private AnalyticsSnapshot? _snapshot;

    // Temporary UI-only test: set false after verifying Month 1 / Month 2.
    // Never pass a fake simulation time to AnalyticsService.
    private const bool TestMonthNavigation = false;
    // null follows the latest visible month, even after a real month rollover.
    private long? _selectedMonth;

    private static long MonthOf(long day) => (day - 1) / 30 + 1;
    private long LatestMonth => _snapshot is null ? 1 :
        Math.Max(MonthOf(_snapshot.CurrentDay), TestMonthNavigation ? 2L : 1L);
    private long SelectedMonth => Math.Clamp(_selectedMonth ?? LatestMonth, 1L, LatestMonth);

    public AnalyticsView()
    {
        InitializeComponent();
        TopProducts.ItemsSource = new[] { "Main Courses", "Starters", "Desserts", "Beverages" }
            .Select(c => ProductCard.Empty(c)).ToArray();
        IsVisibleChanged += (_, e) =>
        {
            if (!(bool)e.NewValue) return;
            _selectedMonth = null;
            UpdateMonthNavigation();
            DrawChart();
        };
    }

    public async Task RefreshAsync(long simulationSecond, bool force = false)
    {
        if (!IsVisible || _refreshing) return;
        if (!force && _refreshClock.ElapsedMilliseconds - _lastRefreshMs < 2000) return;
        _refreshing = true;
        _lastRefreshMs = _refreshClock.ElapsedMilliseconds;
        try
        {
            var snapshot = await _service.GetSnapshotAsync(simulationSecond);
            if (!IsVisible) return;
            if (_snapshot is null || !SameData(_snapshot, snapshot))
                ApplySnapshot(snapshot);
            ErrorNotice.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Analytics read failed: {ex}");
            if (IsVisible)
            {
                ErrorText.Text = _snapshot is null
                    ? "Analytics unavailable. Retrying…"
                    : "Refresh unavailable. Showing last loaded statistics.";
                ErrorNotice.Visibility = Visibility.Visible;
            }
        }
        finally { _refreshing = false; }
    }

    private static bool SameData(AnalyticsSnapshot a, AnalyticsSnapshot b) =>
        a.CurrentDay == b.CurrentDay && a.Lifetime == b.Lifetime && a.Today == b.Today &&
        a.Yesterday == b.Yesterday && a.DailyRevenue.SequenceEqual(b.DailyRevenue) &&
        a.TopProducts.SequenceEqual(b.TopProducts);

    private void ApplySnapshot(AnalyticsSnapshot s)
    {
        RevenueValue.Text = Money(s.Lifetime.RevenueUsd);
        OrdersValue.Text = s.Lifetime.Orders.ToString("N0", Us);
        AverageValue.Text = Money(s.Lifetime.AverageOrderUsd);
        GuestsValue.Text = s.Lifetime.Guests.ToString("N0", Us);
        // Reuse the existing PNG cache. Never filter historic sales by current activation.
        if (_snapshot is null || !_snapshot.TopProducts.SequenceEqual(s.TopProducts))
            TopProducts.ItemsSource = s.TopProducts.Select(p => p.HasSales
                ? new ProductCard(p.CategoryName, p.Name ?? "", MenuImageService.GetImage(p.ImagePath),
                    $"Units Sold: {p.UnitsSold.ToString("N0", Us)}", $"Revenue: {Money(p.RevenueCents / 100m)}", true)
                : ProductCard.Empty(p.CategoryName)).ToArray();
        // A restore/reset may move the real clock backwards.
        if (_snapshot is not null && s.CurrentDay < _snapshot.CurrentDay)
            _selectedMonth = null;
        _snapshot = s;
        if (_selectedMonth.HasValue && _selectedMonth.Value >= LatestMonth)
            _selectedMonth = null;
        UpdateMonthNavigation();
        DrawChart();
    }

    private void UpdateMonthNavigation()
    {
        if (_snapshot is null)
        {
            MonthNavigation.Visibility = Visibility.Collapsed;
            return;
        }
        long latest = LatestMonth;
        long selected = SelectedMonth;
        MonthNavigation.Visibility = latest > 1 ? Visibility.Visible : Visibility.Collapsed;
        MonthLabel.Text = $"Month {selected.ToString(Us)}";
        PreviousMonthButton.IsEnabled = selected > 1;
        NextMonthButton.IsEnabled = selected < latest;
    }

    private void PreviousMonth_Click(object sender, RoutedEventArgs e) => ChangeMonth(-1);
    private void NextMonth_Click(object sender, RoutedEventArgs e) => ChangeMonth(1);

    private void ChangeMonth(int direction)
    {
        if (_snapshot is null) return;
        long next = Math.Clamp(SelectedMonth + direction, 1L, LatestMonth);
        _selectedMonth = next == LatestMonth ? null : next;
        UpdateMonthNavigation();
        DrawChart();
    }

    private void Chart_SizeChanged(object sender, SizeChangedEventArgs e) => DrawChart();

    private void DrawChart()
    {
        if (RevenueChart is null || _snapshot is null) return;
        double w = RevenueChart.ActualWidth, h = RevenueChart.ActualHeight;
        if (w < 100 || h < 65) return;
        RevenueChart.Children.Clear();
        long startDay = (SelectedMonth - 1) * 30 + 1;
        // DailyRevenue contains sparse, real daily aggregates for all past sales.
        // Zero-fill only elapsed days in the selected period, never future days.
        var revenueByDay = _snapshot.DailyRevenue
            .Where(p => p.Day >= startDay && p.Day - startDay < 30)
            .ToDictionary(p => p.Day, p => p.RevenueCents);
        var points = new List<AnalyticsDailyPoint>();
        for (int i = 0; i < 30 && startDay + i <= _snapshot.CurrentDay; i++)
        {
            long day = startDay + i;
            points.Add(new(day, revenueByDay.GetValueOrDefault(day, 0L)));
        }
        double peak = points.Count == 0 ? 0 : points.Max(p => p.RevenueCents) / 100.0;
        double tick = NiceStep(Math.Max(5, peak / 5.0));
        double max = Math.Max(tick * 5, Math.Ceiling(peak / tick) * tick);
        double left = Math.Clamp(40 + max.ToString("N0", Us).Length * 6.8, 61, 114);
        double right = w - 14, top = 10, bottom = h - 25;
        if (right <= left || bottom <= top) return;
        double X(int i) => left + (right - left) * i / 29.0;
        double Y(double v) => bottom - (bottom - top) * v / max;
        for (int i = 0; i <= 5; i++)
        {
            double v = max * i / 5.0, y = Y(v);
            AddLine(left, y, right, y, i == 0 ? Axis : GridLine, 1);
            AddLabel("$" + v.ToString("N0", Us), 15, y - 8, left - 22, 11, TextAlignment.Right);
        }
        AddLine(left, top, left, bottom, Axis, 1);
        var axisTitle = new TextBlock { Text = "Revenue (USD)", FontSize = 11,
            Foreground = LabelBrush, IsHitTestVisible = false,
            RenderTransform = new RotateTransform(-90) };
        Canvas.SetLeft(axisTitle, 1);
        Canvas.SetTop(axisTitle, (top + bottom) / 2 + 35);
        RevenueChart.Children.Add(axisTitle);
        // Use all 30 day labels on a wide display; thin labels on small windows.
        int step = Math.Max(1, (int)Math.Ceiling(19.0 / ((right - left) / 29.0)));
        for (int i = 0; i < 30; i++)
        {
            if (i % step != 0 && i != 29) continue;
            if (i != 29 && 29 - i < step && i != 0) continue;
            double x = X(i);
            string label = (i + 1).ToString(Us);
            double width = Math.Max(35, label.Length * 6.2);
            AddLabel(label, Math.Clamp(x - width / 2, 0, Math.Max(0, w - width)), bottom + 6, width, 11, TextAlignment.Center);
        }
        var line = new Polyline { Stroke = Gold, StrokeThickness = 2.1,
            StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
        foreach (var p in points)
            line.Points.Add(new Point(X((int)(p.Day - startDay)), Y(p.RevenueCents / 100.0)));
        // A soft secondary stroke produces the subtle warm glow without expensive effects.
        if (line.Points.Count > 1)
        {
            RevenueChart.Children.Add(new Polyline { Points = new PointCollection(line.Points),
                Stroke = Gold, StrokeThickness = 5, Opacity = 0.10,
                StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false });
            RevenueChart.Children.Add(line);
        }
        foreach (var p in points)
{
    double x = X((int)(p.Day - startDay));
    double y = Y(p.RevenueCents / 100.0);

    var scale = new ScaleTransform(1, 1);

    // REVENUE DOT
    var dot = new Ellipse
    {
        Width = 5,
        Height = 5,
        Fill = Dot,
        Stroke = Gold,
        StrokeThickness = 0.8,
        RenderTransform = scale,
        RenderTransformOrigin = new Point(0.5, 0.5),
        IsHitTestVisible = false
    };

    Canvas.SetLeft(dot, x - 2.5);
    Canvas.SetTop(dot, y - 2.5);

    RevenueChart.Children.Add(dot);

   // TOOLTIP CONTENT
var tooltipContent = new StackPanel
{
    HorizontalAlignment = HorizontalAlignment.Center
};

tooltipContent.Children.Add(new TextBlock
{
    Text = $"Day {p.Day}",
    FontSize = 10,
    Foreground = BrushFrom("#D5BDA8"),
    HorizontalAlignment = HorizontalAlignment.Center,
    Margin = new Thickness(0, 0, 0, 1)
});

tooltipContent.Children.Add(new TextBlock
{
    Text = Money(p.RevenueCents / 100m),
    FontSize = 12,
    FontWeight = FontWeights.SemiBold,
    Foreground = BrushFrom("#F5C77F"),
    HorizontalAlignment = HorizontalAlignment.Center
});

    // CUSTOM TOOLTIP
    var tooltip = new ToolTip
    {
        Style = (Style)FindResource("RevenueChartToolTipStyle"),
        Content = tooltipContent,
        Placement = System.Windows.Controls.Primitives.PlacementMode.Top,
        VerticalOffset = -5
    };

    // HOVER AREA
    var hit = new Ellipse
    {
        Width = 15,
        Height = 15,
        Fill = Brushes.Transparent,
        ToolTip = tooltip
    };

    ToolTipService.SetInitialShowDelay(hit, 100);
    ToolTipService.SetShowDuration(hit, 60000);

    // HOVER ENTER
    hit.MouseEnter += (_, _) =>
    {
        scale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1.4, TimeSpan.FromMilliseconds(120)));

        scale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            new DoubleAnimation(1.4, TimeSpan.FromMilliseconds(120)));

        dot.Fill = BrushFrom("#FFF2D0");
    };

    // HOVER LEAVE
    hit.MouseLeave += (_, _) =>
    {
        scale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));

        scale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));

        dot.Fill = Dot;
    };

    Canvas.SetLeft(hit, x - 7.5);
    Canvas.SetTop(hit, y - 7.5);

    RevenueChart.Children.Add(hit);
}
    }

    private void AddLine(double x1, double y1, double x2, double y2, Brush brush, double thickness)
    {
        RevenueChart.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
            Stroke = brush, StrokeThickness = thickness, IsHitTestVisible = false });
    }
    private void AddLabel(string text, double x, double y, double width, double size, TextAlignment alignment)
    {
        var label = new TextBlock { Text = text, Width = width, FontSize = size, Foreground = LabelBrush,
            TextAlignment = alignment, IsHitTestVisible = false };
        Canvas.SetLeft(label, x); Canvas.SetTop(label, y); RevenueChart.Children.Add(label);
    }
    private static double NiceStep(double raw)
    {
        double power = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double unit = raw / power;
        return (unit <= 1 ? 1 : unit <= 2 ? 2 : unit <= 5 ? 5 : 10) * power;
    }
    private static string Money(decimal value) => value.ToString("C2", Us);
    private static Brush BrushFrom(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze(); return brush;
    }

    public sealed record ProductCard(string Category, string Name, BitmapSource? Image,
        string UnitsLabel, string RevenueLabel, bool HasSales)
    {
        public System.Windows.Visibility RankVisibility => HasSales ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        public System.Windows.Visibility SalesVisibility => RankVisibility;
        public System.Windows.Visibility EmptyVisibility => HasSales ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        public static ProductCard Empty(string category) => new(category, "", null, "", "", false);
    }
}

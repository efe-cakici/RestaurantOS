using RestaurantOS.ViewModels;
using System.ComponentModel;
using System.Threading;
using System.Windows.Threading;
using RestaurantOS.Services;
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Media;
using System.Windows.Shapes;
using RestaurantOS.Controls;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Linq;
using RestaurantOS.Models;
using Microsoft.Data.Sqlite;
using System.Threading.Tasks;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace RestaurantOS;

public partial class MainWindow : Window
{
    private bool _isFullScreen = false;
    

private readonly SimulationStateRepository _stateRepository = new();
private readonly RestaurantRuntimeService _restaurantRuntime =
    new(enableAutoDelivery: true);
    private readonly TableDetailService _tableDetailService = new();
    private readonly OrderPlacementService _orderPlacementService = new();
    private readonly OrderCancellationService
    _orderCancellationService = new();
    private readonly FloorPlanTableService _floorPlanTableService = new();
    private FloorPlanTableRenderer? _floorPlanTableRenderer;
    private FloorPlanServiceRenderer? _floorPlanServiceRenderer;
    private readonly FloorPlanServiceStateService _floorPlanServiceStateService = new();
    private long? _lastServiceSimulationSecond;

private bool _isTableDetailLoading;
private bool _isTableDetailClosing;
private bool _isDetailOrderOpening;
private long _detailVersion;

private const double TableDetailBlurRadius = 14.0;

private const int TableDetailTransitionMs = 280;

private SimulationClockService? _simulationClock;
private DayCounterViewModel? _dayCounterViewModel;

private bool _clockInitializationStarted;

private readonly DispatcherTimer _autoSaveTimer = new()
{
    Interval = TimeSpan.FromSeconds(1)
};

private bool _isAutoSaving;

private readonly SemaphoreSlim _saveGate = new(1, 1);

private bool _isClosingInProgress;

private bool _closeApproved;

    private Rect _previousBounds;
    private WindowState _previousState;
    private ResizeMode _previousResizeMode;
    private bool _previousTopmost;
    private WindowChrome? _previousChrome;

public MainWindow()
{
    InitializeComponent();
    UpdateWindowChromeVisuals();
    InitializeApplicationSettings();
    SettingsPage.DatabaseActionHandler = RunDatabaseActionAsync;

    NewOrderPage.PlaceOrderHandler = PlaceNewOrderAsync;
    MenuManagementPage.SaveHandler = SaveMenuManagementAsync;
    KitchenPage.CancelOrderHandler = CancelKitchenOrderAsync;
    TableDetailPage.CloseRequested += (_, _) =>
    CloseTableDetail();
    TableDetailPage.NewOrderRequested += TableDetailNewOrderRequested;

    CreateTableHitboxes();
    CreateTableStatusIndicators();
    _floorPlanTableRenderer = new FloorPlanTableRenderer(
        FloorPlanVisualLayer, RestaurantBackground);
    _floorPlanServiceRenderer = new FloorPlanServiceRenderer(
        FloorPlanReadyTrayLayer, FloorPlanWaiterLayer);
    FloorPlanPage.IsVisibleChanged += (_, _) =>
    {
        if (!FloorPlanPage.IsVisible)
        {
            _floorPlanTableRenderer?.Suspend();
            _floorPlanServiceRenderer?.Suspend();
        }
    };

    Loaded += MainWindow_Loaded;
    _autoSaveTimer.Tick += AutoSaveTimer_Tick;
    Closing += MainWindow_Closing;
}

private async System.Threading.Tasks.Task RefreshTableStatusIndicatorsAsync()
{
    var tables = await _floorPlanTableService.GetTablesAsync();
    NewOrderPage.UpdateTableStates(
    tables.ToDictionary(
        table => (long)table.TableId,
        table => table.Status));

    foreach (var indicator in
        TableStatusLayer.Children.OfType<TableStatusIndicator>())
    {
        if (indicator.Tag is not int tableId)
            continue;

        var table = tables.FirstOrDefault(
            t => t.TableId == tableId);

        if (table == null)
            continue;

        if (indicator.Status != table.Status)
        {
            indicator.Status = table.Status;
        }
    }

    // Same snapshot, same existing timer. Visual failures cannot stop simulation.
    try
    {
        if (FloorPlanPage.IsVisible && WindowState != WindowState.Minimized &&
            !_isClosingInProgress)
            _floorPlanTableRenderer?.ApplySnapshots(tables,
                _simulationClock?.TotalElapsedSeconds ?? 0);
        else
            _floorPlanTableRenderer?.Suspend();
    }
    catch (Exception ex)
    {
        System.Diagnostics.Debug.WriteLine($"Floor plan visual refresh failed: {ex}");
    }

    await RefreshFloorPlanServiceAsync();

    // Reuse the already fetched floor statuses; no detail query for a stable table.
    if (TableDetailPage.CurrentSnapshot is { } current &&
        tables.FirstOrDefault(t => t.TableId == current.TableId) is { } active &&
        active.Status != current.Status)
    {
        await RefreshOpenTableDetailAsync(current.TableId);
    }
}

// Called through the existing, serialized status refresh paths. Track slots even
// off-page, but do not render hidden/minimized views.
private async Task RefreshFloorPlanServiceAsync()
{
    if (_isClosingInProgress || _lastServiceSimulationSecond is not long second)
        return;
    try
    {
        var snapshot = await _floorPlanServiceStateService.GetSnapshotAsync(second);
        if (_isClosingInProgress) return;
        if (FloorPlanPage.IsVisible && WindowState != WindowState.Minimized)
            _floorPlanServiceRenderer?.ApplySnapshot(snapshot);
        else
            _floorPlanServiceRenderer?.Suspend();
    }
    catch (Exception ex)
    {
        System.Diagnostics.Debug.WriteLine($"Floor plan service refresh failed: {ex}");
    }
}

private bool IsCurrentTableDetail(long tableId, long version) =>
    !_isClosingInProgress && !_isTableDetailClosing &&
    _detailVersion == version &&
    FloorPlanPage.Visibility == Visibility.Visible &&
    TableDetailOverlay.Visibility == Visibility.Visible &&
    TableDetailPage.CurrentSnapshot?.TableId == tableId;

// Called within the existing save gate, after the runtime lifecycle advances.
private async Task RefreshOpenTableDetailAsync(long tableId)
{
    long version = _detailVersion;
    if (_simulationClock == null || !IsCurrentTableDetail(tableId, version))
        return;

    try
    {
        var snapshot = await _tableDetailService.GetTableAsync(
            tableId, _simulationClock.TotalElapsedSeconds);
        if (snapshot != null && IsCurrentTableDetail(tableId, version))
            TableDetailPage.UpdateTable(snapshot);
    }
    catch (Exception ex)
    {
        // A transient detail refresh failure must not pause the whole simulation.
        // The unchanged old snapshot allows the next tick to retry.
        System.Diagnostics.Debug.WriteLine($"Table detail refresh failed: {ex}");
    }
}

private void CreateTableStatusIndicators()
{
    TableStatusLayer.Children.Clear();

    // Onaylanan Table 01 konumunu referans al.
    var referenceTable = TableHitboxLayout.Definitions
        .First(t => t.TableId == 1);

    double referenceCenterX =
        (referenceTable.Points.Min(p => p.X) +
         referenceTable.Points.Max(p => p.X)) / 2.0;

    double referenceTopY =
        referenceTable.Points.Min(p => p.Y);

    double offsetX = 571 - referenceCenterX;
    double offsetY = 572 - referenceTopY;

    foreach (var definition in TableHitboxLayout.Definitions)
    {
        double centerX =
            (definition.Points.Min(p => p.X) +
             definition.Points.Max(p => p.X)) / 2.0;

        double topY =
            definition.Points.Min(p => p.Y);

        var indicator = new TableStatusIndicator
        {
            Name = $"Table{definition.TableId:D2}Status",
            Tag = definition.TableId,
            Status = TableDetailState.Available
        };

        Canvas.SetLeft(indicator, centerX + offsetX);
        Canvas.SetTop(indicator, topY + offsetY);

        TableStatusLayer.Children.Add(indicator);
    }
}

private async Task CancelKitchenOrderAsync(
    long kitchenJobId)
{
    await _saveGate.WaitAsync();

    try
    {
        if (_simulationClock == null ||
            _isClosingInProgress)
        {
            throw new InvalidOperationException(
                "Restaurant simulation is not available.");
        }

        long simulationSecond =
            _simulationClock.TotalElapsedSeconds;

        // Save the current simulation time.

        await _stateRepository.SaveAsync(
            simulationSecond);

        // Synchronize the current order states.

        await _restaurantRuntime.UpdateAsync(
            simulationSecond);
        _lastServiceSimulationSecond = simulationSecond;

        // Validate and cancel the selected order.

        await _orderCancellationService.CancelOrderAsync(
            kitchenJobId,
            simulationSecond);

        // The cancellation has been committed.
        // Advance the remaining queue and refresh the UI.

        try
        {
            await _restaurantRuntime.UpdateAsync(
                simulationSecond);
            _lastServiceSimulationSecond = simulationSecond;

            await RefreshTableStatusIndicatorsAsync();

            await RefreshKitchenPageAsync(
                simulationSecond);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"Post-cancellation refresh failed: {ex}");
        }
    }
    finally
    {
        _saveGate.Release();
    }
}

private async Task<PlacedOrderResult> PlaceNewOrderAsync(
    OrderPlacementRequest request)
{
    await _saveGate.WaitAsync();

    try
    {
        if (_simulationClock == null ||
            _isClosingInProgress)
        {
            throw new InvalidOperationException(
                "Restaurant simulation is not available.");
        }

        long simulationSecond =
            _simulationClock.TotalElapsedSeconds;

        await _stateRepository.SaveAsync(
            simulationSecond);

        return await _orderPlacementService.PlaceOrderAsync(
            request,
            simulationSecond);
    }
    finally
    {
        _saveGate.Release();
    }
}
private void CashierHitbox_Click(
    object sender,
    MouseButtonEventArgs e)
{
    e.Handled = true;

    NewOrderNav_Click(sender, e);
}
private async void NewOrderNav_Click(
    
    object sender,
    RoutedEventArgs e)
{
    await OpenNewOrderPageAsync();
}

private async Task OpenNewOrderPageAsync()
{
    CloseTableDetailForNavigation();
    FloorPlanPage.Visibility = Visibility.Collapsed;
    KitchenPage.Visibility = Visibility.Collapsed;
    NewOrderPage.Visibility = Visibility.Visible;
    HideMenuManagementPage();
    HideAnalyticsPage();
    HideSettingsPage();

    NewOrderNavButton.Background =
        (Brush)FindResource("SidebarSelectedGlass");

    FloorPlanNavButton.Background = Brushes.Transparent;
    KitchenNavButton.Background = Brushes.Transparent;

    if (_simulationClock != null &&
        !_isClosingInProgress)
    {
        await NewOrderPage.RefreshMenuAsync();
    }
}
// The save gate is released BEFORE asking for draft confirmation.
// The existing timer can therefore keep updating availability during the dialog.
private async void TableDetailNewOrderRequested(object? sender, EventArgs e)
{
    if (_isDetailOrderOpening || _simulationClock == null ||
        TableDetailPage.CurrentSnapshot is not { Status: TableDetailState.Available } current)
        return;

    long tableId = current.TableId;
    long version = _detailVersion;
    bool CanOpen() => IsCurrentTableDetail(tableId, version) &&
        TableDetailPage.CurrentSnapshot?.Status == TableDetailState.Available;
    if (!CanOpen()) return;

    _isDetailOrderOpening = true;
    try
    {
        await _saveGate.WaitAsync();
        try
        {
            if (!CanOpen()) return;
            await RefreshTableStatusIndicatorsAsync();
        }
        finally
        {
            _saveGate.Release();
        }

        if (!CanOpen() || !NewOrderPage.TrySelectTable(tableId, CanOpen))
            return;

        await OpenNewOrderPageAsync();
    }
    catch (Exception ex)
    {
        System.Diagnostics.Debug.WriteLine($"Detail New Order shortcut failed: {ex}");
        if (!_isClosingInProgress)
            MessageBox.Show(this, "New Order could not be opened.\n\n" + ex.Message,
                "RestaurantOS", MessageBoxButton.OK, MessageBoxImage.Error);
    }
    finally
    {
        _isDetailOrderOpening = false;
    }
}

private async void FloorPlanNav_Click(
    object sender,
    RoutedEventArgs e)
{
    bool wasVisible = FloorPlanPage.Visibility == Visibility.Visible;
    CloseTableDetailForNavigation();
    FloorPlanPage.Visibility = Visibility.Visible;
    HideMenuManagementPage();
    HideAnalyticsPage();
    HideSettingsPage();
    KitchenPage.Visibility = Visibility.Collapsed;
    NewOrderPage.Visibility = Visibility.Collapsed;

    FloorPlanNavButton.Background =
        (Brush)FindResource("SidebarSelectedGlass");

    KitchenNavButton.Background = Brushes.Transparent;
    NewOrderNavButton.Background = Brushes.Transparent;

    // Refresh on returning from another page, using the same save gate and query.
    // Startup already performs its own initial refresh.
    if (wasVisible || _dayCounterViewModel == null || _isClosingInProgress)
        return;

    await _saveGate.WaitAsync();
    try
    {
        if (!_isClosingInProgress && FloorPlanPage.IsVisible)
            await RefreshTableStatusIndicatorsAsync();
    }
    catch (Exception ex)
    {
        // The normal one-second refresh will retry.
        System.Diagnostics.Debug.WriteLine($"Floor plan navigation refresh failed: {ex}");
    }
    finally
    {
        _saveGate.Release();
    }
}


private async void KitchenNav_Click(
    object sender,
    RoutedEventArgs e)
{
    CloseTableDetailForNavigation();
    NewOrderPage.Visibility = Visibility.Collapsed;
NewOrderNavButton.Background = Brushes.Transparent;
    FloorPlanPage.Visibility = Visibility.Collapsed;
    KitchenPage.Visibility = Visibility.Visible;
    HideMenuManagementPage();
    HideAnalyticsPage();
    HideSettingsPage();

    KitchenNavButton.Background =
        (Brush)FindResource("SidebarSelectedGlass");

    FloorPlanNavButton.Background =
        Brushes.Transparent;

    await _saveGate.WaitAsync();

    try
    {
        if (_simulationClock == null ||
            _isClosingInProgress)
        {
            return;
        }

        await RefreshKitchenPageAsync(
            _simulationClock.TotalElapsedSeconds);
    }
    finally
    {
        _saveGate.Release();
    }
}
private void HideMenuManagementPage()
{
    MenuManagementPage.Visibility = Visibility.Collapsed;
    MenuManagementNavButton.Background = Brushes.Transparent;
}

private async void MenuManagementNav_Click(object sender, RoutedEventArgs e)
{
    if (_simulationClock == null || _isClosingInProgress) return;
    HideAnalyticsPage();
    HideSettingsPage();
    CloseTableDetailForNavigation();
    FloorPlanPage.Visibility = Visibility.Collapsed;
    NewOrderPage.Visibility = Visibility.Collapsed;
    KitchenPage.Visibility = Visibility.Collapsed;
    FloorPlanNavButton.Background = Brushes.Transparent;
    NewOrderNavButton.Background = Brushes.Transparent;
    KitchenNavButton.Background = Brushes.Transparent;
    MenuManagementPage.Visibility = Visibility.Visible;
    MenuManagementNavButton.Background = (Brush)FindResource("SidebarSelectedGlass");
    await MenuManagementPage.EnsureLoadedAsync();
}

private void HideAnalyticsPage()
{
    AnalyticsPage.Visibility = Visibility.Collapsed;
    AnalyticsNavButton.Background = Brushes.Transparent;
}

private async void AnalyticsNav_Click(object sender, RoutedEventArgs e)
{
    if (_simulationClock == null || _isClosingInProgress) return;
    CloseTableDetailForNavigation();
    FloorPlanPage.Visibility = Visibility.Collapsed;
    NewOrderPage.Visibility = Visibility.Collapsed;
    KitchenPage.Visibility = Visibility.Collapsed;
    HideMenuManagementPage();
    FloorPlanNavButton.Background = Brushes.Transparent;
    NewOrderNavButton.Background = Brushes.Transparent;
    KitchenNavButton.Background = Brushes.Transparent;
    HideSettingsPage();
    AnalyticsPage.Visibility = Visibility.Visible;
    AnalyticsNavButton.Background = (Brush)FindResource("SidebarSelectedGlass");
    await RefreshAnalyticsPageAsync(force: true);
}

// Settings use a separate JSON file; database maintenance uses the existing save gate.
private ApplicationSettings _applicationSettings = new();

private void InitializeApplicationSettings()
{
    string? warning = null;
    try { _applicationSettings = new SettingsService().LoadOrCreate(); }
    catch (Exception ex)
    {
        System.Diagnostics.Debug.WriteLine($"Settings load failed: {ex}");
        warning = "Settings could not be loaded. Defaults are in use; save to repair the file.";
    }
    SidebarRestaurantName.Text = _applicationSettings.RestaurantName;
    SettingsPage.InitializeSettings(_applicationSettings, warning);
    SettingsPage.SettingsSaved += settings =>
    {
        _applicationSettings = settings;
        SidebarRestaurantName.Text = settings.RestaurantName;
    };
}

private void HideSettingsPage()
{
    SettingsPage.Visibility = Visibility.Collapsed;
    SettingsNavButton.Background = Brushes.Transparent;
}

private void SettingsNav_Click(object sender, RoutedEventArgs e)
{
    if (_simulationClock == null || _dayCounterViewModel == null || _isClosingInProgress) return;
    CloseTableDetailForNavigation();
    FloorPlanPage.Visibility = Visibility.Collapsed;
    NewOrderPage.Visibility = Visibility.Collapsed;
    KitchenPage.Visibility = Visibility.Collapsed;
    HideMenuManagementPage();
    HideAnalyticsPage();
    FloorPlanNavButton.Background = Brushes.Transparent;
    NewOrderNavButton.Background = Brushes.Transparent;
    KitchenNavButton.Background = Brushes.Transparent;
    SettingsPage.Visibility = Visibility.Visible;
    SettingsNavButton.Background = (Brush)FindResource("SidebarSelectedGlass");
}

// Explicit, confirmed database maintenance only. No maintenance on startup.
private async Task<string> RunDatabaseActionAsync(DatabaseAction action, string? path)
{
    if (_simulationClock == null || _dayCounterViewModel == null || _isClosingInProgress)
        throw new InvalidOperationException("Restaurant simulation is not available.");
    if ((action == DatabaseAction.Backup || action == DatabaseAction.Restore) && string.IsNullOrWhiteSpace(path))
        throw new ArgumentException("A database filename is required.");

    var clock = _simulationClock;
    bool wasRunning = clock.IsRunning;
    bool timerWasEnabled = _autoSaveTimer.IsEnabled;
    bool gateHeld = false;
    bool applyAttempted = false;
    bool mustClose = false;
    string? stage = null;
    string? safety = null;
    var service = new DatabaseBackupService();

    // This existing flag also blocks normal Closing and any queued order writes.
    _isClosingInProgress = true;
    SidebarPanel.IsEnabled = false;
    _autoSaveTimer.Stop();
    clock.Pause();
    _dayCounterViewModel.Stop();
    try
    {
        await _saveGate.WaitAsync();
        gateHeld = true;
        // Copy the last committed save, without performing any additional live writes.
        if (action == DatabaseAction.Backup)
            return await Task.Run(() => service.CreateBackup(path!));

        if (action == DatabaseAction.Restore)
        {
            stage = await Task.Run(() => service.PrepareRestore(path!));
            safety = await Task.Run(() => service.CreateSafetyBackup("Restore"));
        }
        else if (action == DatabaseAction.Reset)
        {
            safety = await Task.Run(() => service.CreateSafetyBackup("Reset"));
            stage = await Task.Run(() => new SimulationResetService().PrepareReset(safety!));
        }
        else throw new ArgumentOutOfRangeException(nameof(action));

        // From here on, never resume the old in-memory clock, even on failure.
        applyAttempted = true;
        await Task.Run(() => service.ApplyStaged(stage!));
        mustClose = true;
        MessageBox.Show(this, "Operation completed. RestaurantOS will restart.\n\nSafety backup:\n" + safety,
            "RestaurantOS - Database Management", MessageBoxButton.OK, MessageBoxImage.Information);
        try { App.StartReplacementProcess(); }
        catch (Exception ex)
        {
            MessageBox.Show(this, "The database operation completed, but automatic restart failed. Open RestaurantOS again manually.\n\n" + ex.Message,
                "RestaurantOS - Restart", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        return safety!;
    }
    catch (Exception ex) when (applyAttempted)
    {
        // Conservative failure handling: no old clock can overwrite the database.
        mustClose = true;
        MessageBox.Show(this, "The database replacement could not be confirmed. RestaurantOS will close without saving old state. Your verified safety backup is preserved.\n\n" + safety + "\n\n" + ex.Message,
            "RestaurantOS - Database Management", MessageBoxButton.OK, MessageBoxImage.Error);
        return safety ?? string.Empty;
    }
    finally
    {
        DatabaseBackupService.DeleteTemporary(stage);
        if (mustClose)
        {
            _closeApproved = true; // Skip the normal final save: its clock is now obsolete.
            _floorPlanTableRenderer?.Suspend();
            _floorPlanServiceRenderer?.Suspend();
            // Keep _isClosingInProgress true so queued writers cannot run.
            if (gateHeld) _saveGate.Release();
            _ = Dispatcher.BeginInvoke(new Action(Close));
        }
        else
        {
            if (gateHeld) _saveGate.Release();
            _isClosingInProgress = false;
            SidebarPanel.IsEnabled = true;
            if (wasRunning) clock.Start();
            _dayCounterViewModel.Start();
            if (timerWasEnabled) _autoSaveTimer.Start();
        }
    }
}

// Read-only analytics never participates in the simulation save gate.
private async Task RefreshAnalyticsPageAsync(bool force = false)
{
    if (_isClosingInProgress || _simulationClock == null ||
        !AnalyticsPage.IsVisible || WindowState == WindowState.Minimized)
        return;
    try
    {
        await AnalyticsPage.RefreshAsync(
            _lastServiceSimulationSecond ?? _simulationClock.TotalElapsedSeconds, force);
    }
    catch (Exception ex)
    {
        System.Diagnostics.Debug.WriteLine($"Analytics refresh failed: {ex}");
    }
}

private async Task SaveMenuManagementAsync(IReadOnlyDictionary<long, bool> original,
    IReadOnlyDictionary<long, bool> draft)
{
    SidebarPanel.IsEnabled = false;
    await _saveGate.WaitAsync();
    try
    {
        if (_simulationClock == null || _isClosingInProgress)
            throw new InvalidOperationException("Restaurant simulation is not available.");
        var removed = original.Where(p => p.Value && draft.TryGetValue(p.Key, out bool active) && !active)
            .Select(p => p.Key).ToArray();
        if (NewOrderPage.ContainsDraftProducts(removed))
            throw new InvalidOperationException("A product is still in a New Order draft. Remove it from the draft before saving.");
        await new MenuManagementService().SaveAsync(original, draft);
    }
    finally
    {
        _saveGate.Release();
        SidebarPanel.IsEnabled = true;
    }
}

private async Task RefreshKitchenPageAsync(
    long simulationSecond)
{
    if (KitchenPage.Visibility != Visibility.Visible)
        return;

    try
    {
        await KitchenPage.RefreshAsync(simulationSecond);
    }
    catch (Exception ex)
    {
        System.Diagnostics.Debug.WriteLine(
            $"Kitchen refresh failed: {ex}");
    }
}
private void CreateTableHitboxes()
{
    TableHitboxLayer.Children.Clear();
    TableHoverLayer.Children.Clear();

    foreach (var definition in TableHitboxLayout.Definitions)
    {
        var hitbox = new Polygon
        {
            Name = $"Table{definition.TableId:D2}Hitbox",
            Points = new PointCollection(definition.Points),
            Stretch = Stretch.None,

            Fill = Brushes.Transparent,
            Stroke = Brushes.Transparent,
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round,

            Cursor = Cursors.Hand,
            Tag = definition.TableId
        };

        hitbox.MouseLeftButtonDown += TableHitbox_Click;
        TableHitboxLayer.Children.Add(hitbox);
        
// Create smooth selection outline for every table.
{
   var points = definition.Points.ToArray();

Point RoundCorner(Point from, Point to)
{
    Vector direction = to - from;
    double length = direction.Length;

    if (length == 0)
        return from;

    double distance = Math.Min(7.0, length * 0.35);

    return from + direction * (distance / length);
}

var outlineGeometry = new StreamGeometry();

using (var context = outlineGeometry.Open())
{
    context.BeginFigure(
        RoundCorner(points[0], points[^1]),
        false,
        true
    );

    for (int i = 0; i < points.Length; i++)
    {
        Point current = points[i];

        Point next =
            points[(i + 1) % points.Length];

        Point outgoing =
            RoundCorner(current, next);

        Point nextIncoming =
            RoundCorner(next, current);

        context.QuadraticBezierTo(
            current,
            outgoing,
            true,
            true
        );

        context.LineTo(
            nextIncoming,
            true,
            true
        );
    }
}

outlineGeometry.Freeze();

var surfaceHighlight = new System.Windows.Shapes.Path
{
    Data = outlineGeometry,
    Stretch = Stretch.None,

    Fill = Brushes.Transparent,

    Stroke = new SolidColorBrush(
        Color.FromRgb(244, 233, 222)),

    StrokeThickness = 1.8,
    StrokeLineJoin = PenLineJoin.Round,

    Opacity = 0,
    IsHitTestVisible = false,

    Effect = new DropShadowEffect
    {
        Color = Color.FromRgb(244, 233, 222),
        BlurRadius = 7,
        ShadowDepth = 0,
        Opacity = 0.65
    }
};
Panel.SetZIndex(surfaceHighlight, 1);

TableHoverLayer.Children.Add(surfaceHighlight);

// Fare masanÄ±n Ã¼zerine geldiÄŸinde
hitbox.MouseEnter += (_, _) =>
{
    surfaceHighlight.BeginAnimation(
        UIElement.OpacityProperty,
        new DoubleAnimation
        {
            To = 1,
            Duration = new Duration(
                TimeSpan.FromMilliseconds(150))
        });
};
    // Fare masadan uzaklaÅŸtÄ±ÄŸÄ±nda
    hitbox.MouseLeave += (_, _) =>
    {
        surfaceHighlight.BeginAnimation(
            UIElement.OpacityProperty,
            new DoubleAnimation
            {
                To = 0,
                Duration = new Duration(
                    TimeSpan.FromMilliseconds(150))
            });
    };
}


    }
}
private void SetTableDetailInteractionLock(bool locked)
{
    FloorPlanPage.IsEnabled = !locked;
}
private void CloseTableDetailForNavigation()
{
    // Invalidate pending loads even when no overlay is visible yet.
    _detailVersion++;
    if (TableDetailOverlay.Visibility != Visibility.Visible)
        return;

    TableDetailOverlay.Visibility = Visibility.Collapsed;

    TableDetailOverlay.BeginAnimation(
        UIElement.OpacityProperty,
        null);

    TableDetailOverlay.Opacity = 1;

    FloorPlanPage.Effect = null;

    TableDetailPage.ClearTable();

    SetTableDetailInteractionLock(false);

    _isTableDetailClosing = false;
}
private void OpenTableDetail(TableDetailSnapshot detail)
{
    if (_isTableDetailClosing ||
        TableDetailOverlay.Visibility == Visibility.Visible)
    {
        return;
    }

    _detailVersion++;
    TableDetailPage.ShowTable(detail);

    SetTableDetailInteractionLock(true);

    // Blur only the restaurant floor plan.
    var blurEffect = new BlurEffect
    {
        Radius = TableDetailBlurRadius,
        KernelType = KernelType.Gaussian,
        RenderingBias = RenderingBias.Performance
    };

    FloorPlanPage.Effect = blurEffect;

    var blurAnimation = new DoubleAnimation
    {
        From = 0,
        To = TableDetailBlurRadius,
        Duration = TimeSpan.FromMilliseconds(
            TableDetailTransitionMs),
        FillBehavior = FillBehavior.Stop,

        EasingFunction = new CubicEase
        {
            EasingMode = EasingMode.EaseOut
        }
    };

    blurEffect.BeginAnimation(
        BlurEffect.RadiusProperty,
        blurAnimation);

    // Show the detail overlay.
    TableDetailOverlay.Opacity = 1;
    TableDetailOverlay.Visibility = Visibility.Visible;

    var fadeAnimation = new DoubleAnimation
    {
        From = 0,
        To = 1,
        Duration = TimeSpan.FromMilliseconds(
            TableDetailTransitionMs),
        FillBehavior = FillBehavior.Stop,

        EasingFunction = new CubicEase
        {
            EasingMode = EasingMode.EaseOut
        }
    };

    TableDetailOverlay.BeginAnimation(
        UIElement.OpacityProperty,
        fadeAnimation);

    TableDetailPage.Focus();
}

private void CloseTableDetail()
{
    if (TableDetailOverlay.Visibility != Visibility.Visible ||
        _isTableDetailClosing)
    {
        return;
    }

    _isTableDetailClosing = true;
    long closingVersion = ++_detailVersion;

    // Gradually remove the restaurant blur.
    if (FloorPlanPage.Effect is BlurEffect blurEffect)
    {
        double currentRadius = blurEffect.Radius;

        blurEffect.BeginAnimation(
            BlurEffect.RadiusProperty,
            null);

        blurEffect.Radius = 0;

        var blurAnimation = new DoubleAnimation
        {
            From = currentRadius,
            To = 0,
            Duration = TimeSpan.FromMilliseconds(
                TableDetailTransitionMs),
            FillBehavior = FillBehavior.Stop,

            EasingFunction = new CubicEase
            {
                EasingMode = EasingMode.EaseOut
            }
        };

        blurEffect.BeginAnimation(
            BlurEffect.RadiusProperty,
            blurAnimation);
    }

    // Fade out the detail overlay.
    double currentOpacity = TableDetailOverlay.Opacity;

    TableDetailOverlay.BeginAnimation(
        UIElement.OpacityProperty,
        null);

    TableDetailOverlay.Opacity = 0;

    var fadeAnimation = new DoubleAnimation
    {
        From = currentOpacity,
        To = 0,
        Duration = TimeSpan.FromMilliseconds(
            TableDetailTransitionMs),
        FillBehavior = FillBehavior.Stop,

        EasingFunction = new CubicEase
        {
            EasingMode = EasingMode.EaseOut
        }
    };

    fadeAnimation.Completed += (_, _) =>
    {
        if (!_isTableDetailClosing || _detailVersion != closingVersion)
            return;
        TableDetailOverlay.Visibility =
            Visibility.Collapsed;

        TableDetailOverlay.BeginAnimation(
            UIElement.OpacityProperty,
            null);

        TableDetailOverlay.Opacity = 1;

        FloorPlanPage.Effect = null;

        TableDetailPage.ClearTable();

        SetTableDetailInteractionLock(false);

        _isTableDetailClosing = false;
    };

    TableDetailOverlay.BeginAnimation(
        UIElement.OpacityProperty,
        fadeAnimation);
}
private async void TableHitbox_Click(
    object sender,
    MouseButtonEventArgs e)
{
    if (sender is not Polygon hitbox ||
        hitbox.Tag is not int tableId)
    {
        return;
    }

    e.Handled = true;

    if (_simulationClock == null ||
        _dayCounterViewModel == null ||
        _isClosingInProgress ||
       _isTableDetailLoading ||
TableDetailOverlay.Visibility == Visibility.Visible)
    {
        return;
    }

    _isTableDetailLoading = true;
    long loadingVersion = _detailVersion;

    try
    {
        TableDetailSnapshot? detail;

        await _saveGate.WaitAsync();

        try
        {
            if (_isClosingInProgress)
                return;

            long currentSimulationSecond =
                _simulationClock.TotalElapsedSeconds;

            detail = await _tableDetailService.GetTableAsync(
                tableId,
                currentSimulationSecond
            );
        }
        finally
        {
            _saveGate.Release();
        }

        if (_isClosingInProgress || _detailVersion != loadingVersion)
            return;

        if (detail == null)
        {
            MessageBox.Show(
                this,
                "Table could not be found.",
                "RestaurantOS"
            );

            return;
        }

       if (FloorPlanPage.Visibility != Visibility.Visible)
    return;

OpenTableDetail(detail);
    }
    catch (Exception ex)
    {
        if (!_isClosingInProgress)
        {
            MessageBox.Show(
                this,
                "Table details could not be loaded.\n\n" +
                ex.Message,
                "RestaurantOS - Table Detail Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );
        }
    }
    finally
    {
        _isTableDetailLoading = false;
    }
}
// Initialize the simulation clock from SQLite
    private async void MainWindow_Loaded(
        object sender,
        RoutedEventArgs e)
    {
        if (_clockInitializationStarted)
            return;

        _clockInitializationStarted = true;

        try
        {
            // Initialize the local SQLite database.
            await RestaurantOS.Data.DatabaseInitializer.InitializeAsync();
            

            // Load the saved time from SQLite
            var state = await _stateRepository.LoadAsync();

            // Restore the simulation clock
            _simulationClock = new SimulationClockService(
                state.TotalElapsedSeconds
            );

            // Start counting active application time
            _simulationClock.Start();
// Restore the entire restaurant simulation.
long initialServiceSecond = _simulationClock.TotalElapsedSeconds;
await _restaurantRuntime.UpdateAsync(initialServiceSecond);
_lastServiceSimulationSecond = initialServiceSecond;
await RefreshTableStatusIndicatorsAsync();
_dayCounterViewModel =
    new DayCounterViewModel(_simulationClock);

// Connect the ViewModel to the existing Day Counter UI
DayCounterPanel.DataContext = _dayCounterViewModel;

// Start live UI updates
_dayCounterViewModel.Start();

_autoSaveTimer.Start();
// Apply startup preference only once; manual F11 behavior remains unchanged.
if (_applicationSettings.StartInFullscreen && !_isFullScreen)
{
    try { EnterFullScreen(); }
    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Startup fullscreen failed: {ex}"); }
}
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Simulation clock could not be initialized.\n\n"
                + ex.Message,
                "RestaurantOS - Database Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error
            );

            // Prevent starting from zero if loading fails
            Close();
        }
    }

private async void AutoSaveTimer_Tick(
    object? sender,
    EventArgs e)
{
    if (_isAutoSaving ||
        _isClosingInProgress ||
        _simulationClock == null)
    {
        return;
    }

    _isAutoSaving = true;

    try
    {
        await _saveGate.WaitAsync();

        try
        {
            // A queued timer tick must not write old state after restore/reset.
            if (_isClosingInProgress || _simulationClock == null) return;

long elapsedSeconds =
    _simulationClock.TotalElapsedSeconds;

// Persist the central simulation time first.
await _stateRepository.SaveAsync(
    elapsedSeconds
);

// Advance kitchen, delivery and table lifecycle.
await _restaurantRuntime.UpdateAsync(
    elapsedSeconds
);
_lastServiceSimulationSecond = elapsedSeconds;
await RefreshTableStatusIndicatorsAsync();
await RefreshKitchenPageAsync(elapsedSeconds);

// Non-blocking, isolated analytics refresh (only when visible).
_ = RefreshAnalyticsPageAsync();

        }
        finally
        {
            _saveGate.Release();
        }
    }
    catch (Exception ex)
    {
        _autoSaveTimer.Stop();
        _simulationClock?.Pause();

        MessageBox.Show(
            "Automatic simulation save failed.\n\n" +
            ex.Message,
            "RestaurantOS - Save Error",
            MessageBoxButton.OK,
            MessageBoxImage.Error
        );
    }
    finally
    {
        _isAutoSaving = false;
    }
}

private async void MainWindow_Closing(
    object? sender,
    CancelEventArgs e)
{
    // Allow closing after the final save succeeds.
    if (_closeApproved)
        return;

    // Delay window closing until the final save finishes.
    e.Cancel = true;

    // Prevent duplicate closing operations.
    if (_isClosingInProgress)
        return;

    _isClosingInProgress = true;

    // Stop automatic saving and freeze simulation time.
    _autoSaveTimer.Stop();
    _simulationClock?.Pause();
    _dayCounterViewModel?.Stop();

    try
    {
        // Wait for any ongoing automatic save.
        await _saveGate.WaitAsync();

        try
        {
            if (_simulationClock != null)
            {

long finalElapsedSeconds =
    _simulationClock.TotalElapsedSeconds;

// Save the final simulation time.
await _stateRepository.SaveAsync(
    finalElapsedSeconds
);

// Final restaurant synchronization before closing.
await _restaurantRuntime.UpdateAsync(
    finalElapsedSeconds
);

            }
        }
        finally
        {
            _saveGate.Release();
        }

        // Final save completed successfully.
        _closeApproved = true;
    _floorPlanTableRenderer?.Suspend();
    _floorPlanServiceRenderer?.Suspend();

        // Close after the current Closing event has finished.
        _ = Dispatcher.BeginInvoke(
    new Action(Close)
);

    }
    catch (Exception ex)
    {
        _isClosingInProgress = false;

        MessageBox.Show(
            "The final simulation save failed.\n\n" +
            ex.Message +
            "\n\nThe window will remain open.",
            "RestaurantOS - Closing Save Error",
            MessageBoxButton.OK,
            MessageBoxImage.Error
        );
    }
}

    // KÃ¼Ã§Ã¼ltme
    private void Minimize_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    // Normal bÃ¼yÃ¼tme / geri yÃ¼kleme
    private void Maximize_Click(object sender, RoutedEventArgs e)
    {
        if (_isFullScreen)
        {
            ExitFullScreen();
            return;
        }

        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    // Kapatma
    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    // BÃ¼yÃ¼tme simgesini gÃ¼ncelle
    private void Window_StateChanged(object sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            _floorPlanTableRenderer?.Suspend();
            _floorPlanServiceRenderer?.Suspend();
        }

        UpdateWindowChromeVisuals();
    }

    // Keep the thin frame and vector glyph in sync with normal/maximized/F11 modes.
    private void UpdateWindowChromeVisuals()
    {
        bool restore = _isFullScreen || WindowState == WindowState.Maximized;

        if (WindowFrameOutline != null)
            WindowFrameOutline.Visibility =
                !_isFullScreen && WindowState == WindowState.Normal
                    ? Visibility.Visible : Visibility.Collapsed;

        if (MaximizeGlyph != null)
            MaximizeGlyph.Data = Geometry.Parse(restore
                ? "M6,5 V2.5 H13.5 V10 H11 M2.5,5 H11 V13.5 H2.5 Z"
                : "M3,3 H13 V13 H3 Z");

        if (MaximizeButton != null)
        {
            string label = restore ? "Restore" : "Maximize";
            MaximizeButton.ToolTip = label;
            System.Windows.Automation.AutomationProperties.SetName(MaximizeButton, label);
        }
    }

private void Window_PreviewKeyDown(
    object sender,
    KeyEventArgs e)
{
    // Close table details with Escape.
    if (e.Key == Key.Escape &&
        TableDetailOverlay.Visibility == Visibility.Visible)
    {
        CloseTableDetail();

        e.Handled = true;
        return;
    }

    // Existing fullscreen behavior.
    if (e.Key != Key.F11)
        return;

    if (_isFullScreen)
        ExitFullScreen();
    else
        EnterFullScreen();

    e.Handled = true;
}

    // GerÃ§ek tam ekran
    private void EnterFullScreen()
    {
        _previousState = WindowState;
        _previousBounds = RestoreBounds;
        _previousResizeMode = ResizeMode;
        _previousTopmost = Topmost;
        _previousChrome = WindowChrome.GetWindowChrome(this);

        WindowState = WindowState.Normal;

        // Windows pencere kenarlÄ±klarÄ±nÄ± devre dÄ±ÅŸÄ± bÄ±rak
        WindowChrome.SetWindowChrome(this, null);

        ResizeMode = ResizeMode.NoResize;

        // Ana monitÃ¶rÃ¼n tamamÄ±nÄ± kapla
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;

        Topmost = true;
        _isFullScreen = true;
        UpdateWindowChromeVisuals();
    }

    // Normal pencereye geri dÃ¶n
    private void ExitFullScreen()
    {
        Topmost = _previousTopmost;
        ResizeMode = _previousResizeMode;

        WindowChrome.SetWindowChrome(this, _previousChrome);

        Left = _previousBounds.Left;
        Top = _previousBounds.Top;
        Width = _previousBounds.Width;
        Height = _previousBounds.Height;

        _isFullScreen = false;
        WindowState = _previousState;
        UpdateWindowChromeVisuals();
    }
}


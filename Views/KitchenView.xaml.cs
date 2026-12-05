using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using RestaurantOS.ViewModels;
using RestaurantOS.Controls;

namespace RestaurantOS.Views;

public partial class KitchenView : UserControl
{
    private readonly KitchenViewModel _viewModel = new();

    private QueueDisplayRow[] _lastQueueRows =
        Array.Empty<QueueDisplayRow>();

    private long? _lastPreparingJobId;

    private ReadyDisplayRow[] _lastReadyRows =
        Array.Empty<ReadyDisplayRow>();

    private bool _isCancellingOrder;
    private bool _canCancelCurrentPreparation;

    public Func<long, Task>? CancelOrderHandler
    {
        get;
        set;
    }

    // ==========================================
    // CONSTRUCTOR
    // ==========================================

    public KitchenView()
    {
        InitializeComponent();

        ReadySection.Visibility =
            Visibility.Collapsed;

        PreparingSection.Visibility =
            Visibility.Collapsed;

        QueueSection.Visibility =
            Visibility.Collapsed;

        QueueMoreExpander.Visibility =
            Visibility.Collapsed;

        EmptyQueueText.Visibility =
            Visibility.Collapsed;

        QueueOrderCountText.Text =
            "0 Orders";

        KitchenIdleState.Visibility =
            Visibility.Visible;

        KitchenContentScroll.Visibility =
            Visibility.Collapsed;

        PreparingCancelButton.IsEnabled = false;
    }

    // ==========================================
    // REFRESH
    // ==========================================

    public async Task RefreshAsync(long simulationSecond)
    {
        var board = await _viewModel.RefreshAsync(
            simulationSecond);

        UpdateReady(board);

        UpdatePreparing(board);

        UpdateWaitingQueue(board);

        UpdateSummary(board);

        UpdateKitchenVisibility(board);
    }

    // ==========================================
    // KITCHEN VISIBILITY
    // ==========================================

    private void UpdateKitchenVisibility(
        KitchenBoardSnapshot board)
    {
        bool hasReady =
            board.Ready.Count > 0;

        bool hasPreparing =
            board.Preparing != null;

        bool hasQueued =
            board.Queued.Count > 0;

        bool isIdle =
            !hasReady &&
            !hasPreparing &&
            !hasQueued;

        KitchenSummaryPanel.Visibility =
            isIdle
                ? Visibility.Collapsed
                : Visibility.Visible;

        KitchenIdleState.Visibility =
            isIdle
                ? Visibility.Visible
                : Visibility.Collapsed;

        KitchenContentScroll.Visibility =
            isIdle
                ? Visibility.Collapsed
                : Visibility.Visible;

        ReadySection.Visibility =
            hasReady
                ? Visibility.Visible
                : Visibility.Collapsed;

        PreparingSection.Visibility =
            hasPreparing
                ? Visibility.Visible
                : Visibility.Collapsed;

        QueueSection.Visibility =
            hasQueued
                ? Visibility.Visible
                : Visibility.Collapsed;
    }

    // ==========================================
    // SUMMARY COUNTERS
    // ==========================================

    private void UpdateSummary(
        KitchenBoardSnapshot board)
    {
        ReadyCountText.Text =
            board.Ready.Count.ToString();

        PreparingCountText.Text =
            board.Preparing == null
                ? "0"
                : "1";

        QueueCountText.Text =
            board.Queued.Count.ToString();
    }

    // ==========================================
    // READY FOR SERVICE
    // ==========================================

    private void UpdateReady(
        KitchenBoardSnapshot board)
    {
        var rows = board.Ready
            .Select(card => new ReadyDisplayRow(
                KitchenJobId: card.KitchenJobId,

                Table:
                    $"Table {card.TableNumber:D2}",

                Order:
                    $"Order #{card.DailyOrderNumber:D3}"
            ))
            .ToArray();

        ReadySection.Visibility =
            rows.Length > 0
                ? Visibility.Visible
                : Visibility.Collapsed;

        if (!_lastReadyRows.SequenceEqual(rows))
        {
            ReadyOrdersPanel.ItemsSource = rows;

            _lastReadyRows = rows;
        }
    }

    // ==========================================
    // CURRENTLY PREPARING
    // ==========================================

    private void UpdatePreparing(
        KitchenBoardSnapshot board)
    {
        var card = board.Preparing;

        if (card == null)
        {
            PreparingSection.Visibility =
                Visibility.Collapsed;

            PreparingGuestsPanel.ItemsSource =
                null;

            PreparingCancelButton.Tag = null;

            _canCancelCurrentPreparation = false;
            RefreshCancellationButtonState();

            _lastPreparingJobId = null;

            return;
        }

        PreparingSection.Visibility =
            Visibility.Visible;

        PreparingTableText.Text =
            $"Table {card.TableNumber:D2}";

        PreparingOrderText.Text =
            $"Order #{card.DailyOrderNumber:D3}";

        // Remaining preparation time

        int remainingSeconds = Math.Max(
            0,
            card.RemainingPreparationSeconds ?? 0);

        PreparingRemainingText.Text =
            $"{remainingSeconds / 60:D2}:" +
            $"{remainingSeconds % 60:D2}";

        // Cancellation target

        PreparingCancelButton.Tag =
            card.KitchenJobId;

        _canCancelCurrentPreparation = remainingSeconds > 0;
        RefreshCancellationButtonState();

        // Preparation progress

        double percentage =
            card.TotalPreparationSeconds > 0
                ? remainingSeconds * 100.0 /
                  card.TotalPreparationSeconds
                : 0;

        PreparingProgressBar.Value =
            Math.Clamp(percentage, 0, 100);

        // Rebuild guest rows only when the order changes.

        if (_lastPreparingJobId == card.KitchenJobId)
            return;

        var guestRows = card.Items

            .GroupBy(item => item.SeatNumber)

            .OrderBy(group => group.Key)

            .Select(group => new PreparingGuestRow(

                GuestLabel:
                    $"Guest {group.Key:D2}",

                Products: group
                    .Select(item =>
                        item.Quantity > 1
                            ? $"{item.ItemName} \u00D7{item.Quantity}"
                            : item.ItemName)
                    .ToArray()
            ))

            .ToArray();

        PreparingGuestsPanel.ItemsSource =
            guestRows;

        _lastPreparingJobId =
            card.KitchenJobId;
    }

    // ==========================================
    // WAITING QUEUE
    // ==========================================

    private void UpdateWaitingQueue(
        KitchenBoardSnapshot board)
    {
        var rows = board.Queued

            .Select((card, index) =>
                new QueueDisplayRow(

                    KitchenJobId:
                        card.KitchenJobId,

                    Position:
                        $"{index + 1:D2}",

                    Table:
                        $"Table {card.TableNumber:D2}",

                    Order:
                        $"Order #{card.DailyOrderNumber:D3}"
                ))

            .ToArray();

        int totalCount = rows.Length;

        int extraCount =
            Math.Max(0, totalCount - 3);

        // Only rebuild cards when the queue changes.

        if (!_lastQueueRows.SequenceEqual(rows))
        {
            PrimaryQueueItems.ItemsSource =
                rows.Take(3).ToArray();

            ExtraQueueItems.ItemsSource =
                rows.Skip(3).ToArray();

            _lastQueueRows = rows;
        }

        QueueOrderCountText.Text =
            totalCount == 1
                ? "1 Order"
                : $"{totalCount} Orders";

        EmptyQueueText.Visibility =
            totalCount == 0
                ? Visibility.Visible
                : Visibility.Collapsed;

        QueueMoreExpander.Visibility =
            extraCount > 0
                ? Visibility.Visible
                : Visibility.Collapsed;

        QueueMoreExpander.Header =
            extraCount == 1
                ? "+1 more order"
                : $"+{extraCount} more orders";

        if (extraCount == 0)
        {
            QueueMoreExpander.IsExpanded = false;
        }
    }

    // ==========================================
    // ORDER CANCELLATION
    // ==========================================

    private void RefreshCancellationButtonState()
    {
        PreparingCancelButton.IsEnabled =
            _canCancelCurrentPreparation &&
            !_isCancellingOrder &&
            CancelOrderHandler != null;

        PrimaryQueueItems.IsEnabled =
            !_isCancellingOrder && CancelOrderHandler != null;

        ExtraQueueItems.IsEnabled =
            !_isCancellingOrder && CancelOrderHandler != null;
    }

    private async void CancelOrder_Click(
        object sender,
        RoutedEventArgs e)
    {
        e.Handled = true;

        if (_isCancellingOrder ||
            CancelOrderHandler == null)
        {
            return;
        }

        if (sender is not Button button ||
            button.Tag is not long kitchenJobId)
        {
            return;
        }

        // Capture the selected order before confirmation.

        var handler = CancelOrderHandler;

        string orderLabel;

        if (ReferenceEquals(button, PreparingCancelButton))
        {
            orderLabel =
                $"{PreparingTableText.Text} - {PreparingOrderText.Text}";
        }
        else
        {
            var row = _lastQueueRows.FirstOrDefault(
                item => item.KitchenJobId == kitchenJobId);

            if (row == null)
                return;

            orderLabel = $"{row.Table} - {row.Order}";
        }

        _isCancellingOrder = true;
        RefreshCancellationButtonState();

        try
        {
           
string dialogContext;

if (button.DataContext is QueueDisplayRow queueRow)
{
    dialogContext =
        $"{queueRow.Table}  \u00B7  {queueRow.Order}";
}
else
{
    dialogContext =
        $"{PreparingTableText.Text}  \u00B7  " +
        PreparingOrderText.Text;
}

bool confirmed = ConfirmationDialog.Confirm(
    owner: Window.GetWindow(this),

    title: "Cancel order?",

    context: dialogContext,

    message:
        "This order will be removed from the kitchen " +
        "and the table will become available again.",

    confirmText: "Cancel Order",

    cancelText: "Keep Order"
);

if (!confirmed)
    return;


            await handler(kitchenJobId);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "The order could not be cancelled.\n\n" +
                ex.Message,

                "RestaurantOS - Cancellation",

                MessageBoxButton.OK,

                MessageBoxImage.Warning
            );
        }
        finally
        {
            _isCancellingOrder = false;
            RefreshCancellationButtonState();
        }
    }

    // ==========================================
    // DISPLAY MODELS
    // ==========================================

    private sealed record ReadyDisplayRow(
        long KitchenJobId,
        string Table,
        string Order
    );

    private sealed record PreparingGuestRow(
        string GuestLabel,
        string[] Products
    );

    private sealed record QueueDisplayRow(
        long KitchenJobId,
        string Position,
        string Table,
        string Order
    );
}

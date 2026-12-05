
using System;
using System.Threading;
using System.Threading.Tasks;

namespace RestaurantOS.Services;

public sealed record KitchenTickResult(
    long SimulationSecond,
    int CompletedJobCount,
    int DeliveredJobCount,
    KitchenPreparationSnapshot? ActivePreparation
);

public sealed class KitchenRuntimeService
{
    private readonly KitchenQueueService _queueService;

    private readonly KitchenDeliveryService? _deliveryService;

    private readonly SemaphoreSlim _updateGate = new(1, 1);

    public KitchenRuntimeService(
        int? deliverySeconds = null,
        string? connectionString = null)
    {
        if (deliverySeconds is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(deliverySeconds));
        }

        _queueService = new KitchenQueueService(
            connectionString);

        // Delivery is enabled only when a duration is provided.
        if (deliverySeconds.HasValue)
        {
            _deliveryService = new KitchenDeliveryService(
                deliverySeconds.Value,
                connectionString
            );
        }
    }

public KitchenRuntimeService(
    bool enableAutoDelivery,
    string? connectionString = null)
{
    _queueService = new KitchenQueueService(
        connectionString
    );

    if (enableAutoDelivery)
    {
        _deliveryService = new KitchenDeliveryService(
            connectionString: connectionString
        );
    }
}

    public async Task<KitchenTickResult> UpdateAsync(
        long simulationSecond,
        CancellationToken cancellationToken = default)
    {
        if (simulationSecond < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simulationSecond));
        }

        await _updateGate.WaitAsync(cancellationToken);

        try
        {
            // Complete preparation and advance the FIFO queue.
            int completedCount =
                await _queueService.AdvanceQueueAsync(
                    simulationSecond,
                    cancellationToken);

            // Deliver Ready orders if delivery is enabled.
            int deliveredCount = 0;

            if (_deliveryService != null)
            {
                deliveredCount =
                    await _deliveryService.AdvanceDeliveriesAsync(
                        simulationSecond,
                        cancellationToken);
            }

            // Read the active preparation countdown.
            KitchenPreparationSnapshot? activePreparation =
                await _queueService.GetActivePreparationAsync(
                    simulationSecond,
                    cancellationToken);

            return new KitchenTickResult(
                simulationSecond,
                completedCount,
                deliveredCount,
                activePreparation
            );
        }
        finally
        {
            _updateGate.Release();
        }
    }
}

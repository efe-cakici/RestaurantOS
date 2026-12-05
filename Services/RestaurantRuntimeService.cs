
using System;
using System.Threading;
using System.Threading.Tasks;

namespace RestaurantOS.Services;

public sealed record RestaurantRuntimeTickResult(
    KitchenTickResult Kitchen,
    TableLifecycleTickResult Lifecycle
);

public sealed class RestaurantRuntimeService
{
    private readonly KitchenRuntimeService _kitchen;
    private readonly TableLifecycleService _lifecycle;

    private readonly SemaphoreSlim _updateLock = new(1, 1);

    public RestaurantRuntimeService(
        bool enableAutoDelivery,
        string? connectionString = null)
    {
        _kitchen = new KitchenRuntimeService(
            enableAutoDelivery: enableAutoDelivery,
            connectionString: connectionString
        );

        _lifecycle = new TableLifecycleService(
            connectionString
        );
    }

    public async Task<RestaurantRuntimeTickResult> UpdateAsync(
        long simulationSecond)
    {
        if (simulationSecond < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simulationSecond));
        }

        // Prevent overlapping updates in this runtime instance.
        await _updateLock.WaitAsync();

        try
        {
            // 1. Process cooking and automatic deliveries.
            var kitchenResult =
                await _kitchen.UpdateAsync(simulationSecond);

            // 2. Process hidden consumption and cleaning.
            var lifecycleResult =
                await _lifecycle.AdvanceAsync(simulationSecond);

            return new RestaurantRuntimeTickResult(
                kitchenResult,
                lifecycleResult
            );
        }
        finally
        {
            _updateLock.Release();
        }
    }
}

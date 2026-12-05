
namespace RestaurantOS.Models;

public enum KitchenJobStatus
{
    Queued = 0,
    Preparing = 1,
    Ready = 2,
    Served = 3
}

public sealed class KitchenJob
{
    public long KitchenJobId { get; set; }

    public long OrderId { get; set; }

    public KitchenJobStatus Status { get; set; }
        = KitchenJobStatus.Queued;

    public int PreparationSpeedMultiplier { get; set; } = 1;

    public int BasePreparationSeconds { get; set; }

    public int TotalPreparationSeconds { get; set; }

    public long QueuedAtSimulationSecond { get; set; }

    public long? StartedAtSimulationSecond { get; set; }

    public long? ReadyAtSimulationSecond { get; set; }

    public long? ServedAtSimulationSecond { get; set; }
}

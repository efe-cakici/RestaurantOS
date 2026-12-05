
using System;

namespace RestaurantOS.Models;

public sealed class SimulationState
{
    // Single simulation record
    public byte SimulationStateId { get; set; } = 1;

    // Total active application time in seconds
    public long TotalElapsedSeconds { get; set; }

    // Last successful database save (UTC)
    public DateTime LastSavedAtUtc { get; set; }
}

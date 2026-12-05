
using System;
using System.Diagnostics;

namespace RestaurantOS.Services;

public sealed class SimulationClockService
{
    // One simulation day = 30 real-time minutes
    public const int SecondsPerDay = 1800;

    private readonly Stopwatch _stopwatch = new();

    // Elapsed seconds loaded from SQL in the future
    private readonly long _savedElapsedSeconds;

    public SimulationClockService(long savedElapsedSeconds = 0)
    {
        if (savedElapsedSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(savedElapsedSeconds)
            );
        }

        _savedElapsedSeconds = savedElapsedSeconds;
    }

    // Start or resume the clock
    public void Start()
    {
        _stopwatch.Start();
    }

    // Pause the clock
    public void Pause()
    {
        _stopwatch.Stop();
    }

    public bool IsRunning => _stopwatch.IsRunning;

    // Total active time in seconds
    public long TotalElapsedSeconds =>
        _savedElapsedSeconds +
        (long)_stopwatch.Elapsed.TotalSeconds;

    // Day 1, Day 2, Day 3...
    public long DayNumber =>
        (TotalElapsedSeconds / SecondsPerDay) + 1;

    // Time elapsed within the current day
    public int DayElapsedSeconds =>
        (int)(TotalElapsedSeconds % SecondsPerDay);

    // Seconds remaining in the current day
    public int DayRemainingSeconds =>
        SecondsPerDay - DayElapsedSeconds;

    // Progress from 0.0 to 1.0
    public double DayProgress =>
        (double)DayElapsedSeconds / SecondsPerDay;
}

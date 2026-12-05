
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using RestaurantOS.Services;

namespace RestaurantOS.ViewModels;

public sealed class DayCounterViewModel : INotifyPropertyChanged
{
    private readonly SimulationClockService _clock;

    private readonly DispatcherTimer _refreshTimer = new()
    {
        Interval = TimeSpan.FromSeconds(1)
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    // Example: Day 01, Day 02, Day 03...
    public string DayLabel =>
        $"Day {_clock.DayNumber:00}";

    // ProgressBar value between 0 and 100
    public double DayProgressPercent =>
        _clock.DayProgress * 100.0;
        public double DayProgressFraction =>
    _clock.DayProgress;

    public DayCounterViewModel(SimulationClockService clock)
    {
        _clock = clock
            ?? throw new ArgumentNullException(nameof(clock));

        _refreshTimer.Tick += (_, _) => Refresh();

        Refresh();
    }

    // Begin updating the interface
    public void Start()
    {
        Refresh();
        _refreshTimer.Start();
    }

    // Stop updating the interface
    public void Stop()
    {
        _refreshTimer.Stop();
    }

    // Notify WPF that displayed values have changed
    public void Refresh()
{
    OnPropertyChanged(nameof(DayLabel));
    OnPropertyChanged(nameof(DayProgressPercent));
    OnPropertyChanged(nameof(DayProgressFraction));
}

    private void OnPropertyChanged(
        [CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(propertyName)
        );
    }
}

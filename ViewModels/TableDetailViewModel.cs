using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Media;
using RestaurantOS.Services;

namespace RestaurantOS.ViewModels;

public sealed class TableDetailViewModel
    : INotifyPropertyChanged
{
    private TableDetailSnapshot? _snapshot;

    public TableDetailSnapshot? Snapshot =>
        _snapshot;

    public string TableNumberText =>
        _snapshot is null
            ? string.Empty
            : $"Table {_snapshot.TableNumber:D2}";

    public string TableTitle =>
        TableNumberText;

    public string StatusText =>
        _snapshot?.Status.ToString()
        ?? string.Empty;

    public string GuestCountText =>
        $"{_snapshot?.GuestCount ?? 0}/4";

    public string TotalPriceText =>
        "$" + ((_snapshot?.TotalPriceCents ?? 0) / 100m)
            .ToString(
                "F2",
                CultureInfo.InvariantCulture);

   public Brush StatusBrush => _snapshot?.Status switch
{
    TableDetailState.Available =>
        new SolidColorBrush(
            Color.FromRgb(138, 199, 163)),

    TableDetailState.Preparing =>
        new SolidColorBrush(
            Color.FromRgb(230, 192, 120)),

    TableDetailState.Occupied =>
        new SolidColorBrush(
            Color.FromRgb(229, 143, 133)),

    TableDetailState.Cleaning =>
        new SolidColorBrush(
            Color.FromRgb(150, 181, 213)),

    _ => Brushes.White
};

    public void Update(TableDetailSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        _snapshot = snapshot;

        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(string.Empty));
    }

    public void Clear()
    {
        _snapshot = null;

        PropertyChanged?.Invoke(
            this,
            new PropertyChangedEventArgs(string.Empty));
    }

    public event PropertyChangedEventHandler?
        PropertyChanged;
}
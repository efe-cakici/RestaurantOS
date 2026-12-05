
using System;
using System.Collections.Generic;
using System.Linq;

namespace RestaurantOS.Services;

// Internal business logic only.
// Never expose consumption time in the user interface.
public sealed class TableConsumptionTimingService
{
    public int CalculateSeconds(
        IEnumerable<(long SessionGuestId, int ConsumptionSeconds)>
            orderItems)
    {
        ArgumentNullException.ThrowIfNull(orderItems);

        var items = orderItems.ToArray();

        if (items.Length == 0)
        {
            throw new ArgumentException(
                "The order must contain at least one product.",
                nameof(orderItems));
        }

        // Validate the saved consumption data.
        if (items.Any(item =>
            item.SessionGuestId <= 0 ||
            item.ConsumptionSeconds < 0))
        {
            throw new ArgumentException(
                "Invalid guest or consumption duration.",
                nameof(orderItems));
        }

        // Each guest contributes only their longest
        // product consumption duration.
        var guestMaximums = items
            .GroupBy(item => item.SessionGuestId)
            .Select(group =>
                group.Max(item => item.ConsumptionSeconds))
            .ToArray();

        if (guestMaximums.Length > 4)
        {
            throw new InvalidOperationException(
                "A table session cannot contain more than 4 guests.");
        }

        // Average guest maximums, rounding up to
        // the nearest whole simulation second.
        long totalSeconds = guestMaximums
            .Sum(seconds => (long)seconds);

        int guestCount = guestMaximums.Length;

        long averageSeconds =
            (totalSeconds + guestCount - 1) / guestCount;

        return checked((int)averageSeconds);
    }
}

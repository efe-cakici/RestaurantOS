
using System;
using System.Collections.Generic;

namespace RestaurantOS.Services;

public readonly record struct PreparationTimingResult(
    int BasePreparationSeconds,
    int TotalPreparationSeconds
);

public static class OrderTimingService
{
    public static PreparationTimingResult CalculatePreparation(
        IEnumerable<(long SessionGuestId, int PreparationSeconds)> orderItems,
        int speedMultiplier)
    {
        ArgumentNullException.ThrowIfNull(orderItems);

        if (speedMultiplier is not (1 or 10))
        {
            throw new ArgumentOutOfRangeException(
                nameof(speedMultiplier),
                "Preparation speed must be 1 or 10."
            );
        }

        var longestTimeByGuest = new Dictionary<long, int>();

        foreach (var item in orderItems)
        {
            if (item.SessionGuestId <= 0)
            {
                throw new ArgumentException(
                    "SessionGuestId must be positive."
                );
            }

            if (item.PreparationSeconds < 0)
            {
                throw new ArgumentException(
                    "Preparation time cannot be negative."
                );
            }

            if (longestTimeByGuest.TryGetValue(
                item.SessionGuestId,
                out int currentLongest))
            {
                longestTimeByGuest[item.SessionGuestId] =
                    Math.Max(currentLongest, item.PreparationSeconds);
            }
            else
            {
                longestTimeByGuest.Add(
                    item.SessionGuestId,
                    item.PreparationSeconds
                );
            }
        }

        if (longestTimeByGuest.Count is < 1 or > 4)
        {
            throw new ArgumentException(
                "An order must contain items for 1 to 4 guests."
            );
        }

        long sumOfLongestTimes = 0;

        foreach (int seconds in longestTimeByGuest.Values)
        {
            sumOfLongestTimes += seconds;
        }

        // Two chefs work on the same table order.
        int baseSeconds = checked(
            (int)((sumOfLongestTimes + 1) / 2)
        );

        // Apply the order-specific preparation speed.
        int totalSeconds = checked(
            (int)(((long)baseSeconds + speedMultiplier - 1)
                / speedMultiplier)
        );

        return new PreparationTimingResult(
            baseSeconds,
            totalSeconds
        );
    }
}

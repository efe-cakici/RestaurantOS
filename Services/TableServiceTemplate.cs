using System;
using System.Collections.Generic;

namespace RestaurantOS.Services;

public enum ServiceSlotType
{
    Food,
    Beverage
}

public sealed record ServiceSlot(
    ServiceSlotType Type,
    double Right,
    double Forward
)
{
    public FoodAnchor ToScene(VisualSeat seat)
    {
        return TableSeatGeometry.ToScene(
            seat,
            Right,
            Forward);
    }
}

public static class TableServiceTemplate
{
    private static ServiceSlot F(
        double right,
        double forward = 0)
    {
        return new ServiceSlot(
            ServiceSlotType.Food,
            right,
            forward);
    }

    private static ServiceSlot B(
        double right,
        double forward = 0)
    {
        return new ServiceSlot(
            ServiceSlotType.Beverage,
            right,
            forward);
    }

    public static IReadOnlyList<ServiceSlot> GetSlots(
        int foodCount,
        int beverageCount)
    {
        if (foodCount < 0 || beverageCount < 0)
        {
            throw new ArgumentOutOfRangeException();
        }

        return (foodCount, beverageCount) switch
        {
            // Empty order.
            (0, 0) => Array.Empty<ServiceSlot>(),

            // 1 product.
            (1, 0) => new[]
            {
                F(0)
            },

            (0, 1) => new[]
            {
                B(0)
            },

            // 2 products.
            (2, 0) => new[]
            {
                F(-32),
                F(32)
            },

            (1, 1) => new[]
            {
                F(-20),
                B(27)
            },

            (0, 2) => new[]
            {
                B(-20),
                B(20)
            },

            // 3 products.
            (3, 0) => new[]
            {
                F(-32),
                F(32),
                F(0, 65)
            },

            (2, 1) => new[]
            {
                F(-55),
                F(8),
                B(53)
            },

            (1, 2) => new[]
            {
                F(-40),
                B(8),
                B(43)
            },

            (0, 3) => new[]
            {
                B(-35),
                B(0),
                B(35)
            },

            // 4 products.
            (4, 0) => new[]
            {
                F(-32),
                F(32),
                F(-32, 65),
                F(32, 65)
            },

            (3, 1) => new[]
            {
                F(-55),
                F(8),
                F(-23.5, 65),
                B(53)
            },

            (2, 2) => new[]
            {
                F(-40),
                F(-18, 65),
                B(8),
                B(43)
            },

            (1, 3) => new[]
            {
                F(-55),
                B(-7),
                B(28),
                B(63)
            },

            (0, 4) => new[]
            {
                B(-52.5),
                B(-17.5),
                B(17.5),
                B(52.5)
            },

            _ => throw new ArgumentException(
                "Unsupported service template.")
        };
    }
}
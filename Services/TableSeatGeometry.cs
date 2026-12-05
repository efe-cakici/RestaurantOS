using System;

namespace RestaurantOS.Services;

public sealed record SeatGeometry(
    FoodAnchor Origin,
    FoodAnchor Right,
    FoodAnchor Forward
)
{
    public FoodAnchor ToScene(
        double right,
        double forward)
    {
        return new FoodAnchor(
            Origin.X
                + Right.X * right
                + Forward.X * forward,

            Origin.Y
                + Right.Y * right
                + Forward.Y * forward
        );
    }
}

public static class TableSeatGeometry
{
    private const double PerspectiveRatio = 0.54;

    private static readonly double AxisScale =
        1.0 / Math.Sqrt(2.0);

    public static SeatGeometry GetGeometry(
        VisualSeat seat)
    {
        var origin =
            TableDetailLayout.GetFoodAnchor(seat);

        var (fx, fy, rx, ry) = seat switch
        {
            VisualSeat.UpperLeft =>
                (1, 1, -1, 1),

            VisualSeat.UpperRight =>
                (-1, 1, -1, -1),

            VisualSeat.LowerLeft =>
                (1, -1, 1, 1),

            VisualSeat.LowerRight =>
                (-1, -1, 1, -1),

            _ => throw new ArgumentOutOfRangeException(
                nameof(seat))
        };

        var forward = new FoodAnchor(
            fx * AxisScale,
            fy * AxisScale * PerspectiveRatio
        );

        var right = new FoodAnchor(
            rx * AxisScale,
            ry * AxisScale * PerspectiveRatio
        );

        return new SeatGeometry(
            Origin: origin,
            Right: right,
            Forward: forward
        );
    }

    public static FoodAnchor ToScene(
        VisualSeat seat,
        double right,
        double forward)
    {
        return GetGeometry(seat)
            .ToScene(right, forward);
    }
}
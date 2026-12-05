using System;

namespace RestaurantOS.Services;

public sealed record CutleryPlacement(
    VisualSeat Seat,
    string ImagePath,
    double X,
    double Y,
    double Size
);

public static class TableCutleryService
{
    private const string CutleryFolder =
        "Assets/TableDetail/Decorations/Cutlery";

    private const double RightOffset = 70;
    private const double ForwardOffset = -22;

    public static string GetImagePath(
        VisualSeat seat)
    {
        string fileName = seat switch
        {
            VisualSeat.UpperLeft =>
                "Cutlery_BackLeft.png",

            VisualSeat.UpperRight =>
                "Cutlery_BackRight.png",

            VisualSeat.LowerLeft =>
                "Cutlery_FrontLeft.png",

            VisualSeat.LowerRight =>
                "Cutlery_FrontRight.png",

            _ => throw new ArgumentOutOfRangeException(
                nameof(seat))
        };

        return $"{CutleryFolder}/{fileName}";
    }

    public static CutleryPlacement? GetPlacement(
        VisualSeat seat)
    {
        string imagePath = GetImagePath(seat);

        double size =
            TableAssetSizingService
                .GetCutleryCanvasSize(imagePath);

        if (size <= 0)
            return null;

        var position =
            TableSeatGeometry.ToScene(
                seat,
                RightOffset,
                ForwardOffset);

        return new CutleryPlacement(
            Seat: seat,
            ImagePath: imagePath,
            X: position.X,
            Y: position.Y,
            Size: size
        );
    }
}
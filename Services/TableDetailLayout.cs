using System;
using System.Collections.Generic;
using System.Linq;


namespace RestaurantOS.Services;

public sealed record FoodAnchor(
    double X,
    double Y
);

public sealed record FoodPlacement(
    TableProductDetail Product,
    double X,
    double Y,
    double Size
);

public static class TableDetailLayout
{
    public const double SceneWidth = 1024;
    public const double SceneHeight = 1024;

    private const double TableCenterX = 512;
    private const double TableCenterY = 445;
    public static IReadOnlyList<FoodAnchor> GetServiceZone(
    VisualSeat seat)
{
    var (directionX, directionY) = seat switch
    {
        VisualSeat.UpperLeft  => (-1, -1),
        VisualSeat.UpperRight => ( 1, -1),
        VisualSeat.LowerLeft  => (-1,  1),
        VisualSeat.LowerRight => ( 1,  1),

        _ => throw new ArgumentOutOfRangeException(
            nameof(seat))
    };

    const double centerX = 512;
    const double centerY = 444;

    var points = new (double X, double Y)[]
    {
        (12, 102),
        (162, 24),
        (162, 10),
        (12, 10)
    };

    return points
        .Select(point => new FoodAnchor(
            centerX + point.X * directionX,
            centerY + point.Y * directionY))
        .ToArray();
}

    public static FoodAnchor GetFoodAnchor(
        VisualSeat seat)
    {
        return seat switch
        {
            VisualSeat.UpperLeft =>
                new FoodAnchor(420, 406),

            VisualSeat.UpperRight =>
                new FoodAnchor(604, 406),

            VisualSeat.LowerLeft =>
                new FoodAnchor(420, 484),

            VisualSeat.LowerRight =>
                new FoodAnchor(604, 484),

            _ => throw new ArgumentOutOfRangeException(
                nameof(seat))
        };
    }


   public static double GetFoodSize(
    string? categoryCode)
{
    return categoryCode switch
    {
        "MC" => 116,
        "ST" => 92,
        "BV" => 64,
        "DS" => 84,

        _ => 84
    };
}

    private static int GetCategoryPriority(
        string? categoryCode)
    {
        return categoryCode switch
        {
            "MC" => 0,
            "ST" => 1,
            "DS" => 2,
            "BV" => 3,

            _ => 4
        };
    }

    public static IReadOnlyList<FoodPlacement>
        GetFoodPlacements(
            VisualSeat seat,
            IReadOnlyList<TableProductDetail> products)
    {
        var placements = new List<FoodPlacement>();

        if (products.Count == 0)
            return placements;

        var orderedProducts = products
            .OrderBy(p =>
                GetCategoryPriority(p.CategoryCode))
            .ThenBy(p => p.OrderItemId)
            .ToArray();

        var anchor = GetFoodAnchor(seat);

        double directionX =
            seat is VisualSeat.UpperLeft
                 or VisualSeat.LowerLeft
                ? -1 : 1;

        double directionY =
            seat is VisualSeat.UpperLeft
                 or VisualSeat.UpperRight
                ? -1 : 1;

        // Single product.
        if (orderedProducts.Length == 1)
        {
            var product = orderedProducts[0];

            placements.Add(new FoodPlacement(
                Product: product,
                X: anchor.X,
                Y: anchor.Y,
               Size: TableAssetSizingService
    .GetFoodCanvasSize(product) * 0.90
            ));

            return placements;
        }

        // Perspective-aware positions.
        var slots = new (double X, double Y)[]
        {
            (100, 33),
            (40, 70),
            (38, 25),
            (102, 68)
        };

        double scale = orderedProducts.Length switch
        {
            2 => 0.85,
            3 => 0.76,
            4 => 0.68,
            _ => 0.60
        };

        for (int i = 0;
             i < orderedProducts.Length;
             i++)
        {
            var product = orderedProducts[i];

            int slotIndex = i % slots.Length;

            var slot = slots[slotIndex];

            double x =
                TableCenterX +
                directionX * slot.X;

            double y =
                TableCenterY +
                directionY * slot.Y;

           double size =
    TableAssetSizingService
        .GetFoodCanvasSize(product)
    * scale;

            // Compact layout for larger orders.
            if (orderedProducts.Length > 4)
            {
                int groupCount =
                    1 + (orderedProducts.Length
                         - 1 - slotIndex)
                        / slots.Length;

                int groupIndex =
                    i / slots.Length;

                int columns = (int)Math.Ceiling(
                    Math.Sqrt(groupCount));

                int rows = (int)Math.Ceiling(
                    groupCount / (double)columns);

                int row = groupIndex / columns;
                int column = groupIndex % columns;

                double cellWidth = 44.0 / columns;
                double cellHeight = 34.0 / rows;

                x += (column - (columns - 1) / 2.0)
                     * cellWidth;

                y += (row - (rows - 1) / 2.0)
                     * cellHeight;

                size = Math.Min(
                    size,
                    Math.Min(
                        cellWidth * 1.2,
                        cellHeight * 1.5));
            }

            placements.Add(new FoodPlacement(
                Product: product,
                X: x,
                Y: y,
                Size: size
            ));
        }

        return placements;
    }

    public static string? GetFoodImagePath(
        string? itemCode)
    {
        if (string.IsNullOrWhiteSpace(itemCode))
            return null;

        string code = itemCode
            .Replace("-", "")
            .Trim()
            .ToUpperInvariant();

        if (code.Length != 5)
            return null;

        if (!int.TryParse(
                code[2..],
                out int itemNumber))
        {
            return null;
        }

        string? folder = code[..2] switch
        {
            "MC" when itemNumber is >= 1 and <= 20
                => "MainCourses",

            "ST" when itemNumber is >= 1 and <= 20
                => "Starters",

            "BV" when itemNumber is >= 1 and <= 16
                => "Beverages",

            "DS" when itemNumber is >= 1 and <= 16
                => "Desserts",

            _ => null
        };

        if (folder == null)
            return null;

        return
            $"Assets/TableDetail/Foods/" +
            $"{folder}/{code}.png";
    }
}
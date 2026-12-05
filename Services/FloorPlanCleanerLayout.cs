using System.Collections.Generic;
using System.Windows;

namespace RestaurantOS.Services;

// Independent cleaner geometry; existing table/guest placements remain unchanged.
public sealed record FloorPlanCleanerPlacement(
    int TableId, Point ClothContact, Point SourceClothContact, double VisibleHeight)
{
    public string AssetPath => $"Assets/FloorPlan/Cleaner/Cleaner_Table{TableId:D2}.png";
}

public static class FloorPlanCleanerLayout
{
    // Target contacts are in the 1600 x 900 FloorPlan canvas.
    // Source contacts are in the original 1024 x 1024 PNGs.
    // Initial calibration for visual testing; uniform scaling preserves proportions.
    public static IReadOnlyDictionary<int, FloorPlanCleanerPlacement> Tables { get; } =
        new Dictionary<int, FloorPlanCleanerPlacement>
        {
            [1] = new(1, new(591, 625.5), new(708, 485), 120),
            [2] = new(2, new(813, 594.3), new(360, 486), 120),
            [3] = new(3, new(981, 571.5), new(320, 474), 120),
            [4] = new(4, new(673, 704.5), new(686, 478), 120),
            [5] = new(5, new(858, 674.5), new(708, 471), 120),
            [6] = new(6, new(1088, 642.5), new(320, 478), 120),
            [7] = new(7, new(1251, 612.5), new(303, 498), 120),
            [8] = new(8, new(332, 370), new(302, 509), 112),
            [9] = new(9, new(438, 318), new(710, 476), 112),
            [10] = new(10, new(548, 357), new(690, 499), 112),
            [11] = new(11, new(605, 259.7), new(704, 480), 112),
            [12] = new(12, new(788, 315), new(340, 504), 112),
            [13] = new(13, new(871, 233), new(329, 478), 112),
        };
}

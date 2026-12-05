
using System.Collections.Generic;
using System.Windows;

namespace RestaurantOS.Services;

public sealed record FloorPlanReadyTrayPlacement(int SlotId, Point BaseContact)
{
    public const string AssetPath = "Assets/FloorPlan/Decorations/ReadyTray.png";
    public static Point SourceBaseContact { get; } = new(512, 766);
    public const double VisibleWidth = 39;
}

public static class FloorPlanReadyTrayLayout
{
    public static IReadOnlyList<FloorPlanReadyTrayPlacement> Slots { get; } =
        new List<FloorPlanReadyTrayPlacement>
        {
            new(1, new(544, 557)),
            new(2, new(597, 547)),
            new(3, new(650, 537))
        }.AsReadOnly();
}

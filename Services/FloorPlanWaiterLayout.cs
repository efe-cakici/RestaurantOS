using System.Collections.Generic;
using System.Windows;

namespace RestaurantOS.Services;

// Geometry is independent of tables, customers and cleaner layout.
// SourceAnchor is a point in the original 1024 x 1024 PNG.
public sealed record FloorPlanWaiterPlacement(
    string AssetPath,
    Point TargetAnchor,
    Point SourceAnchor,
    double VisibleHeight,
    string Occlusion = "");

public static class FloorPlanWaiterLayout
{
    // Narrow, local railing segments only. Clip the waiter itself; never copy
    // background pixels over a customer's face, a tablecloth or a cleaner.
    private const string Rail08 = "F1 " +
        "M 294,426 L 445,398 L 445,402 L 294,430 Z " +
        "M 365,412 L 372,412 L 372,461 L 365,461 Z " +
        "M 294,473 L 445,445 L 445,449 L 294,477 Z";

    private const string Rail10 = "F1 " +
        "M 445,398 L 522,383 L 522,387 L 445,402 Z " +
        "M 513,386 L 518,386 L 518,435 L 513,435 Z " +
        "M 445,445 L 555,424 L 555,428 L 445,449 Z";

    private const string Rail12 = "F1 " +
        "M 820,327 L 888,314 L 888,318 L 820,331 Z " +
        "M 803,334 L 810,334 L 810,379 L 803,379 Z " +
        "M 800,377 L 888,360 L 888,364 L 800,381 Z";

    // Pickup anchors are measured at the hand contact, not the feet.
    // They now align with the revised left-clustered ready tray slots.


public static IReadOnlyList<FloorPlanWaiterPlacement> Pickups { get; } =
    new List<FloorPlanWaiterPlacement>
    {
        new("Assets/FloorPlan/Waiter/Waiter_Pickup_Slot01.png",
            new(544, 553), new(512, 417), 123),

        new("Assets/FloorPlan/Waiter/Waiter_Pickup_Slot02.png",
            new(597, 543), new(512, 417), 123),

        new("Assets/FloorPlan/Waiter/Waiter_Pickup_Slot03.png",
            new(650, 533), new(512, 425), 123)
    }.AsReadOnly();


    // KEEP THIS EXACTLY AS IS
    public static FloorPlanWaiterPlacement Stairs { get; } =
        new(
            "Assets/FloorPlan/Waiter/Waiter_Stairs_WithTray.png",
            new(1080, 410),
            new(604, 907),
            119
        );

    // Delivery poses:
    // Table01 is the visual reference.
    // Other tables are slightly enlarged so the tray appears close to the same size.
    public static IReadOnlyDictionary<int, FloorPlanWaiterPlacement> Deliveries { get; } =
        new Dictionary<int, FloorPlanWaiterPlacement>
        {
            // LOWER FLOOR
            [1] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table01.png",
                new(551.00, 689.00),
                new(466, 907),
                124
            ),
            [2] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table02.png",
                new(852.08, 657.65),
                new(598, 907),
                129
            ),
            [3] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table03.png",
                new(1021.00, 635.00),
                new(560, 907),
                129
            ),
            [4] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table04.png",
                new(631.00, 768.00),
                new(414, 907),
                128
            ),
            [5] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table05.png",
                new(816.00, 739.00),
                new(434, 907),
                128
            ),
            [6] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table06.png",
                new(1128.00, 707.00),
                new(546, 907),
                129
            ),
            [7] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table07.png",
                new(1292.00, 676.00),
                new(583, 907),
                130
            ),

            // UPPER FLOOR
            [8] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table08.png",
                new(368.50, 433.50),
                new(560, 907),
                122,
                Rail08
            ),
            [9] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table09.png",
                new(366.80, 382.50),
                new(466, 907),
                122
            ),
            [10] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table10.png",
                new(509.00, 415.50),
                new(406, 907),
                122,
                Rail10
            ),
            [11] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table11.png",
                new(568.50, 319.00),
                new(437, 907),
                122
            ),
            [12] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table12.png",
                new(826.50, 373.50),
                new(576, 907),
                123,
                Rail12
            ),
            [13] = new(
                "Assets/FloorPlan/Waiter/Waiter_Deliver_Table13.png",
                new(909.50, 292.00),
                new(571, 907),
                123
            ),
        };
}
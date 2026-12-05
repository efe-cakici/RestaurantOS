using System.Collections.Generic;
using System.Windows;

namespace RestaurantOS.Models;

public sealed record TableHitboxDefinition(
    int TableId,
    IReadOnlyList<Point> Points
);
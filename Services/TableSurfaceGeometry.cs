using System;
using System.Collections.Generic;
using System.Linq;

namespace RestaurantOS.Services;

public static class TableSurfaceGeometry
{
    public const double CenterX = 512;
    public const double CenterY = 444;

    // Inside the gold border of the original 1024 px tablecloth.
    public const double HalfWidth = 245;
    public const double HalfHeight = 129;

    public static IReadOnlyList<FoodAnchor> GetBoundary() => new[]
    {
        new FoodAnchor(CenterX, CenterY - HalfHeight),
        new FoodAnchor(CenterX + HalfWidth, CenterY),
        new FoodAnchor(CenterX, CenterY + HalfHeight),
        new FoodAnchor(CenterX - HalfWidth, CenterY)
    };

    public static bool ContainsPoint(double x, double y) =>
        Math.Abs(x - CenterX) / HalfWidth + Math.Abs(y - CenterY) / HalfHeight <= 1.0;

    public static bool ContainsFootprint(IReadOnlyList<FoodAnchor> points) =>
        points.Count > 0 && points.All(p => ContainsPoint(p.X, p.Y));

    public static bool ContainsEllipse(double x, double y, double radiusX, double radiusY)
    {
        if (radiusX < 0 || radiusY < 0) return false;
        double rx = radiusX / HalfWidth, ry = radiusY / HalfHeight;
        return Math.Abs(x - CenterX) / HalfWidth + Math.Abs(y - CenterY) / HalfHeight
            + Math.Sqrt(rx * rx + ry * ry) <= 1.0;
    }
}

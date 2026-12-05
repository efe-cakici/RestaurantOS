using System;

namespace RestaurantOS.Services;

public static class TableAssetSizingService
{
    public static double GetFoodCanvasSize(
        TableProductDetail product)
    {
        string? imagePath =
            TableDetailLayout.GetFoodImagePath(
                product.ItemCode);

        var metrics =
            VisualAssetMetricsService.GetMetrics(
                imagePath);

        if (metrics == null ||
            !metrics.HasVisiblePixels)
        {
            return TableDetailLayout.GetFoodSize(
                product.CategoryCode);
        }

        string? category =
            product.CategoryCode?.ToUpperInvariant();

        var (targetWidth, targetHeight) =
            category switch
            {
                "MC" => (
                    92.0,
                    double.PositiveInfinity),

                "ST" => (
                    74.0,
                    double.PositiveInfinity),

                "DS" => (
                    67.0,
                    double.PositiveInfinity),

                "BV" => (44.0, 50.0),

                _ => (
                    67.0,
                    double.PositiveInfinity)
            };

        return FitVisibleArea(
            metrics,
            targetWidth,
            targetHeight);
    }

    public static double GetCutleryCanvasSize(
        string imagePath)
    {
        var metrics =
            VisualAssetMetricsService.GetMetrics(
                imagePath);

        if (metrics == null ||
            !metrics.HasVisiblePixels)
        {
            return 0;
        }

        return FitVisibleArea(
            metrics,
            70.0,
            double.PositiveInfinity);
    }

    private static double FitVisibleArea(
        VisualAssetMetrics metrics,
        double targetWidth,
        double targetHeight)
    {
        double widthScale =
            targetWidth / metrics.VisibleWidth;

        double heightScale =
            targetHeight / metrics.VisibleHeight;

        double scale = Math.Min(
            widthScale,
            heightScale);

        double sourceSize = Math.Max(
            metrics.PixelWidth,
            metrics.PixelHeight);

        return sourceSize * scale;
    }
}
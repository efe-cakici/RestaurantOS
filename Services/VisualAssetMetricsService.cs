using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RestaurantOS.Services;

public sealed record VisualAssetMetrics(
    int PixelWidth,
    int PixelHeight,
    Int32Rect VisibleBounds
)
{
    public int VisibleWidth =>
        VisibleBounds.Width;

    public int VisibleHeight =>
        VisibleBounds.Height;

    public bool HasVisiblePixels =>
        VisibleWidth > 0 &&
        VisibleHeight > 0;

    public double VisibleWidthRatio =>
        VisibleWidth / (double)PixelWidth;

    public double VisibleHeightRatio =>
        VisibleHeight / (double)PixelHeight;

    public double VisibleCenterX =>
        VisibleBounds.X + VisibleWidth / 2.0;

    public double VisibleCenterY =>
        VisibleBounds.Y + VisibleHeight / 2.0;
}

public static class VisualAssetMetricsService
{
    private const byte AlphaThreshold = 16;

    private static readonly ConditionalWeakTable<
        BitmapSource,
        VisualAssetMetrics> MetricsCache = new();

    public static VisualAssetMetrics? GetMetrics(
        string? imagePath)
    {
        var source =
            VisualAssetService.GetImage(imagePath);

        if (source == null)
            return null;

        return MetricsCache.GetValue(
            source,
            Measure);
    }

    private static VisualAssetMetrics Measure(
        BitmapSource source)
    {
        BitmapSource converted = source;

        if (source.Format != PixelFormats.Bgra32)
        {
            converted = new FormatConvertedBitmap(
                source,
                PixelFormats.Bgra32,
                null,
                0);
        }

        int width = converted.PixelWidth;
        int height = converted.PixelHeight;

        int stride = checked(width * 4);

        var pixels =
            new byte[checked(height * stride)];

        converted.CopyPixels(
            pixels,
            stride,
            0);

        int minX = width;
        int minY = height;

        int maxX = -1;
        int maxY = -1;

        for (int y = 0; y < height; y++)
        {
            int rowOffset = y * stride;

            for (int x = 0; x < width; x++)
            {
                int alphaIndex =
                    rowOffset + x * 4 + 3;

                if (pixels[alphaIndex] < AlphaThreshold)
                    continue;

                minX = Math.Min(minX, x);
                minY = Math.Min(minY, y);

                maxX = Math.Max(maxX, x);
                maxY = Math.Max(maxY, y);
            }
        }

        if (maxX < minX || maxY < minY)
        {
            return new VisualAssetMetrics(
                width,
                height,
                Int32Rect.Empty);
        }

        var bounds = new Int32Rect(
            minX,
            minY,
            maxX - minX + 1,
            maxY - minY + 1);

        return new VisualAssetMetrics(
            width,
            height,
            bounds);
    }
}
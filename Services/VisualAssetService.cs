using System;
using System.IO;
using System.Collections.Concurrent;
using System.Windows.Media.Imaging;

namespace RestaurantOS.Services;

public static class VisualAssetService
{
    private static readonly ConcurrentDictionary<string, BitmapSource>
        ImageCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly string AssetRoot =
        Path.GetFullPath(
            Path.Combine(
                AppContext.BaseDirectory,
                "Assets"))
        + Path.DirectorySeparatorChar;

    public static BitmapSource? GetImage(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
            return null;

        try
        {
            if (Path.IsPathRooted(imagePath))
                return null;

            string fullPath = Path.GetFullPath(
                Path.Combine(
                    AppContext.BaseDirectory,
                    imagePath));

            // Only allow files inside the Assets directory.
            if (!fullPath.StartsWith(
                AssetRoot,
                StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            // Only PNG visual assets are supported.
            if (!string.Equals(
                Path.GetExtension(fullPath),
                ".png",
                StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            // Return an already loaded image.
            if (ImageCache.TryGetValue(
                fullPath,
                out var cachedImage))
            {
                return cachedImage;
            }

            // Missing assets must not crash the application.
            if (!File.Exists(fullPath))
            {
                System.Diagnostics.Debug.WriteLine(
                    $"Visual asset not found: {imagePath}");

                return null;
            }

            return ImageCache.GetOrAdd(
                fullPath,
                LoadImage);
        }
        catch (Exception ex) when (
            ex is IOException ||
            ex is UnauthorizedAccessException ||
            ex is ArgumentException ||
            ex is NotSupportedException ||
            ex is FormatException ||
            ex is InvalidOperationException)
        {
            System.Diagnostics.Debug.WriteLine(
                $"Visual asset loading failed: " +
                $"{imagePath} - {ex.Message}");

            return null;
        }
    }

    private static BitmapSource LoadImage(string fullPath)
    {
        using var stream = File.OpenRead(fullPath);

        var bitmap = new BitmapImage();

        bitmap.BeginInit();

        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;

        bitmap.EndInit();
        bitmap.Freeze();

        return bitmap;
    }

    public static int CachedImageCount =>
        ImageCache.Count;

    public static void ClearCache()
    {
        ImageCache.Clear();
    }
}
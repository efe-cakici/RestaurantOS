
using System;
using System.IO;
using System.Collections.Concurrent;
using System.Windows.Media.Imaging;

namespace RestaurantOS.Services;

public static class MenuImageService
{
    private static readonly ConcurrentDictionary<string, BitmapSource>
        ImageCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly string AssetRoot =
        Path.GetFullPath(
            Path.Combine(
                AppContext.BaseDirectory,
                "Assets",
                "MenuItems"))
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

            // Only allow files inside the menu asset folder.
            if (!fullPath.StartsWith(
                AssetRoot,
                StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (!string.Equals(
                Path.GetExtension(fullPath),
                ".png",
                StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (ImageCache.TryGetValue(
                fullPath,
                out var cachedImage))
            {
                return cachedImage;
            }

            if (!File.Exists(fullPath))
                return null;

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
                $"Menu image loading failed: {imagePath} - {ex.Message}");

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

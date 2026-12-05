using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Media.Imaging;

namespace RestaurantOS.Services;

public static class TableclothService
{
    private const string ClothPath =
        "Assets/TableDetail/Decorations/Tablecloth.png";

    private const string VariantsFolder =
        "Assets/TableDetail/Decorations/TableclothVariants";

    public static BitmapSource? GetOverlay(
        string baseImagePath,
        bool protectLowerLeft,
        bool protectLowerRight)
    {
        // No foreground customers.
        if (!protectLowerLeft && !protectLowerRight)
        {
            return VisualAssetService.GetImage(ClothPath);
        }

        // Select the pre-masked tablecloth.
        string fileName = Path.GetFileName(baseImagePath);

        if (string.IsNullOrWhiteSpace(fileName))
            return null;

        string variantPath =
            $"{VariantsFolder}/{fileName}";

        var image =
            VisualAssetService.GetImage(variantPath);

        if (image == null)
        {
            Debug.WriteLine(
                $"Missing tablecloth variant: {variantPath}");

            return null;
        }

        return image;
    }
}
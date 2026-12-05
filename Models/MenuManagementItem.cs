using System.Globalization;

namespace RestaurantOS.Models;

public sealed record MenuManagementItem(
    long MenuItemId, string CategoryCode, string ItemCode, string Name,
    long PriceCents, string? ImagePath, bool IsActive, int DisplayOrder)
{
    public string PriceLabel => (PriceCents / 100m).ToString("C2", CultureInfo.GetCultureInfo("en-US"));
}

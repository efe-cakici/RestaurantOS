namespace RestaurantOS.Models;

public sealed record AnalyticsTopProduct(
    string CategoryCode,
    string CategoryName,
    long? MenuItemId,
    string? Name,
    string? ImagePath,
    long UnitsSold,
    long RevenueCents)
{
    public bool HasSales => MenuItemId.HasValue && UnitsSold > 0;
}

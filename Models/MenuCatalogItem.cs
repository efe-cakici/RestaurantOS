
namespace RestaurantOS.Models;

public sealed class MenuCatalogItem
{
    public int MenuItemId { get; init; }

    public string ItemCode { get; init; } = string.Empty;

    public string NameEn { get; init; } = string.Empty;

    public decimal PriceUsd { get; init; }

    public int PreparationSeconds { get; init; }

    public string? ImagePath { get; init; }

    public int CategoryId { get; init; }

    public string CategoryCode { get; init; } = string.Empty;

    public string CategoryName { get; init; } = string.Empty;

    public byte CategoryDisplayOrder { get; init; }

    public short ItemDisplayOrder { get; init; }
}

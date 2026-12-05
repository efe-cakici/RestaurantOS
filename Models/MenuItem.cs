
using System;

namespace RestaurantOS.Models;

public class MenuItem
{
    // Primary Key
    public int MenuItemId { get; set; }

    // Category Relationship
    public int CategoryId { get; set; }

    // Product Identity
    public string ItemCode { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    public string NameTr { get; set; } = string.Empty;

    // Price
    public decimal PriceUsd { get; set; }

    // Duration (Seconds)
    public int PreparationSeconds { get; set; }

    public int ConsumptionSeconds { get; set; }

    // Menu Availability
    public bool? IsActive { get; set; }

    // Display
    public short DisplayOrder { get; set; }

    public string? ImagePath { get; set; }

    // Database Record
    public DateTime CreatedAtUtc { get; set; }
}

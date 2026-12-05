namespace RestaurantOS.Models;

public sealed record MenuManagementCategory(string Code, string Name, int Total, int Minimum)
{
    public static IReadOnlyList<MenuManagementCategory> All { get; } = Array.AsReadOnly(
        new MenuManagementCategory[]
        {
            new("MC", "Main Courses", 20, 10),
            new("ST", "Starters", 20, 10),
            new("BV", "Beverages", 16, 8),
            new("DS", "Desserts", 16, 8)
        });
}

namespace RestaurantOS.Models;

public sealed record ApplicationSettings
{
    public string RestaurantName { get; init; } = "RestaurantOS";
    public bool StartInFullscreen { get; set; } = true;
}

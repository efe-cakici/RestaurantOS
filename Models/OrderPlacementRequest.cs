
namespace RestaurantOS.Models;

public sealed record OrderPlacementRequest(
    long TableId,
    int PreparationSpeedMultiplier,
    IReadOnlyList<OrderGuestRequest> Guests
);

public sealed record OrderGuestRequest(
    int SeatNumber,
    string Gender,
    IReadOnlyList<OrderProductRequest> Products
);

public sealed record OrderProductRequest(
    long MenuItemId,
    int Quantity
);

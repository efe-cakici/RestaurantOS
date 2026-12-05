namespace RestaurantOS.Models;

public sealed record AnalyticsMetrics(long RevenueCents, long Orders, long Guests)
{
    public decimal RevenueUsd => RevenueCents / 100m;
    public decimal AverageOrderUsd => Orders == 0 ? 0m : RevenueUsd / Orders;
    public static AnalyticsMetrics Empty { get; } = new(0, 0, 0);
}

public sealed record AnalyticsDailyPoint(long Day, long RevenueCents);

public sealed record AnalyticsSnapshot(
    long CurrentDay,
    AnalyticsMetrics Lifetime,
    AnalyticsMetrics Today,
    AnalyticsMetrics Yesterday,
    IReadOnlyList<AnalyticsDailyPoint> DailyRevenue,
    IReadOnlyList<AnalyticsTopProduct> TopProducts);

using Microsoft.Data.Sqlite;
using RestaurantOS.Data;
using RestaurantOS.Models;

namespace RestaurantOS.Services;

public sealed class AnalyticsService
{
    private readonly string _connectionString;

    public AnalyticsService(string? connectionString = null)
    {
        var builder = new SqliteConnectionStringBuilder(
            connectionString ?? DatabaseInitializer.ConnectionString);
        // This service must never create or modify the real database.
        builder.Mode = SqliteOpenMode.ReadOnly;
        builder.DefaultTimeout = 2;
        _connectionString = builder.ToString();
    }

    // SQLite async calls are synchronous internally; keep aggregation off the UI thread.
    public Task<AnalyticsSnapshot> GetSnapshotAsync(long simulationSecond) =>
        Task.Run(() => ReadSnapshot(simulationSecond));

    private const string EligibleOrders = """
        WITH Eligible AS (
            SELECT o.OrderId, o.TotalPriceCents, s.GuestCount,
                   k.ServedAtSimulationSecond AS ServedSecond
            FROM Orders o
            JOIN TableSessions s ON s.TableSessionId = o.TableSessionId
            JOIN KitchenJobs k ON k.OrderId = o.OrderId
            WHERE k.Status = 3
              AND k.ServedAtSimulationSecond IS NOT NULL
              AND k.ServedAtSimulationSecond <= $now
              AND NOT EXISTS (SELECT 1 FROM OrderCancellations c WHERE c.OrderId = o.OrderId)
        )
        """;

    private const string MetricsSql = EligibleOrders + """
        
        SELECT COALESCE(SUM(TotalPriceCents), 0), COUNT(*), COALESCE(SUM(GuestCount), 0)
        FROM Eligible
        """;

    private const string DailySql = EligibleOrders + """
        
        SELECT CAST(ServedSecond / $secondsPerDay AS INTEGER) + 1 AS DayNumber,
               SUM(TotalPriceCents), COUNT(*), SUM(GuestCount)
        FROM Eligible
        GROUP BY DayNumber
        ORDER BY DayNumber
        """;

    private const string TopSql = EligibleOrders + """
        , ProductSales AS (
            SELECT m.CategoryId, m.MenuItemId,
                   SUM(i.Quantity) AS UnitsSold,
                   SUM(i.Quantity * i.UnitPriceCents) AS RevenueCents
            FROM Eligible e
            JOIN OrderItems i ON i.OrderId = e.OrderId
            JOIN MenuItems m ON m.MenuItemId = i.MenuItemId
            GROUP BY m.CategoryId, m.MenuItemId
        ), Ranked AS (
            SELECT *, ROW_NUMBER() OVER (
                PARTITION BY CategoryId
                ORDER BY UnitsSold DESC, RevenueCents DESC, MenuItemId ASC
            ) AS Position
            FROM ProductSales
        )
        SELECT c.CategoryCode, c.CategoryName, r.MenuItemId, m.NameEn, m.ImagePath,
               COALESCE(r.UnitsSold, 0), COALESCE(r.RevenueCents, 0)
        FROM Categories c
        LEFT JOIN Ranked r ON r.CategoryId = c.CategoryId AND r.Position = 1
        LEFT JOIN MenuItems m ON m.MenuItemId = r.MenuItemId
        WHERE c.CategoryCode IN ('MC','ST','BV','DS')
        ORDER BY CASE c.CategoryCode WHEN 'MC' THEN 1 WHEN 'ST' THEN 2 WHEN 'DS' THEN 3 ELSE 4 END
        """;

    private AnalyticsSnapshot ReadSnapshot(long simulationSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(simulationSecond);
        long currentDay = simulationSecond / SimulationClockService.SecondsPerDay + 1;
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        // Deferred read transaction: all three queries see one consistent snapshot.
        using var transaction = connection.BeginTransaction(deferred: true);
        SqliteCommand Command(string sql)
        {
            var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            command.Parameters.AddWithValue("$now", simulationSecond);
            return command;
        }
        AnalyticsMetrics lifetime;
        using (var command = Command(MetricsSql))
        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read()) throw new InvalidOperationException("Analytics totals unavailable.");
            lifetime = new(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2));
        }
        var daily = new Dictionary<long, AnalyticsMetrics>();
        using (var command = Command(DailySql))
        {
            command.Parameters.AddWithValue("$secondsPerDay", SimulationClockService.SecondsPerDay);
            using var reader = command.ExecuteReader();
            while (reader.Read())
                daily.Add(reader.GetInt64(0), new(reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3)));
        }
        var top = new List<AnalyticsTopProduct>();
        using (var command = Command(TopSql))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
                top.Add(new(reader.GetString(0), reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetInt64(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.GetInt64(5), reader.GetInt64(6)));
        }
        transaction.Commit();
        // Always return four slots, including on an empty catalog or empty sales.
        var categories = new[] {
    ("MC", "Main Courses"),
    ("ST", "Starters"),
    ("DS", "Desserts"),
    ("BV", "Beverages")
};
        var ordered = categories.Select(c => top.FirstOrDefault(p => p.CategoryCode == c.Item1)
            ?? new AnalyticsTopProduct(c.Item1, c.Item2, null, null, null, 0, 0)).ToArray();
        // Keep all historic daily aggregates in memory, not one rolling 30-day slice.
        // The view fills zero-sales elapsed days only for its selected month.
        // No synthetic data and no writes; all queries still use the real $now.
        var points = daily.OrderBy(p => p.Key)
            .Select(p => new AnalyticsDailyPoint(p.Key, p.Value.RevenueCents))
            .ToArray();
        return new(currentDay, lifetime,
            daily.GetValueOrDefault(currentDay, AnalyticsMetrics.Empty),
            daily.GetValueOrDefault(currentDay - 1, AnalyticsMetrics.Empty), points, ordered);
    }
}

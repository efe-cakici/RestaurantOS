
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;
using RestaurantOS.Models;

namespace RestaurantOS.Services;

// One product belonging to a particular guest.
public sealed record KitchenBoardItem(
    int SeatNumber,
    string ItemName,
    int Quantity,
    long UnitPriceCents
);

// Data required to display one Kitchen order card.
public sealed record KitchenBoardCard(
    long KitchenJobId,
    long OrderId,
    int TableNumber,
    int FloorNumber,
    int GuestCount,
    KitchenJobStatus Status,
    long TotalPriceCents,
    int TotalPreparationSeconds,
    int? RemainingPreparationSeconds,
    long QueuedAtSimulationSecond,
    long? ReadyAtSimulationSecond,
    long? ServedAtSimulationSecond,
    long? DeliveryFinishesAtSimulationSecond,
    IReadOnlyList<KitchenBoardItem> Items
)
{
    public long DailyOrderNumber { get; init; }
}

public sealed class KitchenBoardService
{
    private readonly string _connectionString;

    public KitchenBoardService(string? connectionString = null)
    {
        _connectionString =
            connectionString ?? DatabaseInitializer.ConnectionString;
    }

    public async Task<IReadOnlyList<KitchenBoardCard>> GetBoardAsync(
        long simulationSecond,
        CancellationToken cancellationToken = default)
    {
        if (simulationSecond < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simulationSecond));
        }

        await using var connection =
            new SqliteConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();

        
        command.CommandText = """
            WITH NumberedOrders AS (
                SELECT
                    OrderId,
                    ROW_NUMBER() OVER (
                        PARTITION BY
                            PlacedAtSimulationSecond / 1800
                        ORDER BY
                            PlacedAtSimulationSecond,
                            OrderId
                    ) AS DailyOrderNumber
                FROM Orders
            )

            SELECT
                kj.KitchenJobId,
                kj.OrderId,
                kj.Status,
                rt.TableNumber,
                rt.FloorNumber,
                ts.GuestCount,
                o.TotalPriceCents,
                kj.TotalPreparationSeconds,
                kj.QueuedAtSimulationSecond,
                kj.StartedAtSimulationSecond,
                kj.ReadyAtSimulationSecond,
                kj.ServedAtSimulationSecond,
                kds.DeliveryFinishesAtSimulationSecond,
                oi.OrderItemId,
                sg.SeatNumber,
                oi.ItemNameSnapshot,
                oi.Quantity,
                oi.UnitPriceCents,
                numbered.DailyOrderNumber

            FROM KitchenJobs kj

            INNER JOIN Orders o
                ON o.OrderId = kj.OrderId

            INNER JOIN NumberedOrders numbered
                ON numbered.OrderId = o.OrderId

            INNER JOIN TableSessions ts
                ON ts.TableSessionId = o.TableSessionId

            INNER JOIN RestaurantTables rt
                ON rt.TableId = ts.TableId

            LEFT JOIN KitchenDeliverySchedules kds
                ON kds.KitchenJobId = kj.KitchenJobId

            LEFT JOIN OrderItems oi
                ON oi.OrderId = o.OrderId

            LEFT JOIN SessionGuests sg
                ON sg.SessionGuestId = oi.SessionGuestId

            WHERE kj.Status <> 3
               OR kj.KitchenJobId IN (
                   SELECT KitchenJobId
                   FROM KitchenJobs
                   WHERE Status = 3
                   ORDER BY
                       ServedAtSimulationSecond DESC,
                       KitchenJobId DESC
                   LIMIT 20
               )

            ORDER BY
                CASE kj.Status
                    WHEN 1 THEN 0
                    WHEN 0 THEN 1
                    WHEN 2 THEN 2
                    ELSE 3
                END,

                CASE WHEN kj.Status = 3
                    THEN kj.ServedAtSimulationSecond
                END DESC,

                CASE WHEN kj.Status <> 3
                    THEN kj.QueuedAtSimulationSecond
                END ASC,

                kj.KitchenJobId,
                sg.SeatNumber,
                oi.OrderItemId;
            """;

        var cards = new Dictionary<long, KitchenBoardCard>();

        var itemLists =
            new Dictionary<long, List<KitchenBoardItem>>();

        var orderedIds = new List<long>();

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            long jobId = reader.GetInt64(0);

            if (!cards.ContainsKey(jobId))
            {
                var status =
                    (KitchenJobStatus)reader.GetInt32(2);

                int totalPreparationSeconds =
                    reader.GetInt32(7);

                long? startedAt = reader.IsDBNull(9)
                    ? null
                    : reader.GetInt64(9);

                int? remainingSeconds = null;

                // Only actively preparing jobs have a countdown.
                if (status == KitchenJobStatus.Preparing
                    && startedAt.HasValue)
                {
                    long elapsed = Math.Max(
                        0,
                        simulationSecond - startedAt.Value
                    );

                    remainingSeconds = (int)Math.Max(
                        0,
                        (long)totalPreparationSeconds - elapsed
                    );
                }

                var items = new List<KitchenBoardItem>();

                var card = new KitchenBoardCard(
                    KitchenJobId: jobId,
                    OrderId: reader.GetInt64(1),
                    TableNumber: reader.GetInt32(3),
                    FloorNumber: reader.GetInt32(4),
                    GuestCount: reader.GetInt32(5),
                    Status: status,
                    TotalPriceCents: reader.GetInt64(6),
                    TotalPreparationSeconds: totalPreparationSeconds,
                    RemainingPreparationSeconds: remainingSeconds,
                    QueuedAtSimulationSecond: reader.GetInt64(8),
                    ReadyAtSimulationSecond: reader.IsDBNull(10)
                        ? null
                        : reader.GetInt64(10),
                    ServedAtSimulationSecond: reader.IsDBNull(11)
                        ? null
                        : reader.GetInt64(11),
                    DeliveryFinishesAtSimulationSecond:
                        reader.IsDBNull(12)
                            ? null
                            : reader.GetInt64(12),
                Items: items
)
{
    DailyOrderNumber = reader.GetInt64(18)
};

                cards.Add(jobId, card);
                itemLists.Add(jobId, items);
                orderedIds.Add(jobId);
            }

            // An order may have multiple products.
            if (!reader.IsDBNull(13))
            {
                itemLists[jobId].Add(
                    new KitchenBoardItem(
                        SeatNumber: reader.GetInt32(14),
                        ItemName: reader.GetString(15),
                        Quantity: reader.GetInt32(16),
                        UnitPriceCents: reader.GetInt64(17)
                    )
                );
            }
        }

        return orderedIds
            .Select(id => cards[id])
            .ToArray();
    }
}

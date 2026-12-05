
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;
using RestaurantOS.Models;

namespace RestaurantOS.Services;

public enum TableDetailState
{
    Available = 0,
    Preparing = 1,
    Occupied = 2,
    Cleaning = 3
}

public sealed record TableProductDetail(
    long OrderItemId,
    string ItemName,
    int Quantity,
    long UnitPriceCents,
    long LineTotalCents,
    string? ItemCode = null
)
{
    public string? CategoryCode =>
        ItemCode is { Length: >= 2 }
            ? ItemCode[..2]
            : null;
}

public sealed record TableGuestDetail(
    int SeatNumber,
    string Gender,
    IReadOnlyList<TableProductDetail> Products
);

public sealed record TableDetailSnapshot(
    long TableId,
    int TableNumber,
    int FloorNumber,
    TableDetailState Status,
    long? TableSessionId,
    int GuestCount,
    long? OrderId,
    long TotalPriceCents,
    KitchenJobStatus? KitchenStatus,
    int? RemainingPreparationSeconds,
    IReadOnlyList<TableGuestDetail> Guests
);

public sealed class TableDetailService
{
    private readonly string _connectionString;

    public TableDetailService(
        string? connectionString = null)
    {
        _connectionString =
            connectionString ?? DatabaseInitializer.ConnectionString;
    }

    public async Task<TableDetailSnapshot?> GetTableAsync(
        long tableId,
        long simulationSecond,
        CancellationToken cancellationToken = default)
    {
        if (tableId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tableId));
        }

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
            SELECT
                rt.TableId,
                rt.TableNumber,
                rt.FloorNumber,
                rt.Status,

                ts.TableSessionId,
                ts.GuestCount,

                o.OrderId,
                o.TotalPriceCents,

                kj.Status,
                kj.TotalPreparationSeconds,
                kj.StartedAtSimulationSecond,

                sg.SessionGuestId,
                sg.SeatNumber,
                sg.Gender,

                oi.OrderItemId,
                oi.ItemNameSnapshot,
                oi.Quantity,
                oi.UnitPriceCents,
                mi.ItemCode

            FROM RestaurantTables rt

            LEFT JOIN TableSessions ts
                ON ts.TableId = rt.TableId
                AND
                (
                    (
                        rt.Status IN (1, 2)
                        AND ts.EndedAtSimulationSecond IS NULL
                    )
                    OR
                    (
                        rt.Status = 3
                        AND EXISTS
                        (
                            SELECT 1
                            FROM TableCleaningCycles tcc
                            WHERE tcc.TableId = rt.TableId
                              AND tcc.TableSessionId = ts.TableSessionId
                              AND tcc.CompletedAtSimulationSecond IS NULL
                        )
                    )
                )

            LEFT JOIN Orders o
                ON o.TableSessionId = ts.TableSessionId

            LEFT JOIN KitchenJobs kj
                ON kj.OrderId = o.OrderId

            LEFT JOIN SessionGuests sg
                ON sg.TableSessionId = ts.TableSessionId

            LEFT JOIN OrderItems oi
                ON oi.OrderId = o.OrderId
                AND oi.SessionGuestId = sg.SessionGuestId

            LEFT JOIN MenuItems mi
                ON mi.MenuItemId = oi.MenuItemId

            WHERE rt.TableId = $tableId

            ORDER BY
                sg.SeatNumber,
                oi.OrderItemId;
            """;

        command.Parameters.AddWithValue(
            "$tableId", tableId);

        await using var reader =
            await command.ExecuteReaderAsync(
                cancellationToken);

        // The table does not exist.
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        int tableNumber = reader.GetInt32(1);
        int floorNumber = reader.GetInt32(2);

        var tableStatus =
            (TableDetailState)reader.GetInt32(3);

        long? sessionId = reader.IsDBNull(4)
            ? null
            : reader.GetInt64(4);

        int guestCount =
    tableStatus == TableDetailState.Cleaning ||
    tableStatus == TableDetailState.Available ||
    reader.IsDBNull(5)
        ? 0
        : reader.GetInt32(5);

        long? orderId = reader.IsDBNull(6)
            ? null
            : reader.GetInt64(6);

        long totalPriceCents = reader.IsDBNull(7)
            ? 0
            : reader.GetInt64(7);

        KitchenJobStatus? kitchenStatus =
            reader.IsDBNull(8)
                ? null
                : (KitchenJobStatus)reader.GetInt32(8);

        int? remainingPreparationSeconds = null;

        if (kitchenStatus == KitchenJobStatus.Preparing
            && !reader.IsDBNull(9)
            && !reader.IsDBNull(10))
        {
            int totalPreparation = reader.GetInt32(9);
            long startedAt = reader.GetInt64(10);

            long elapsed = Math.Max(
                0,
                simulationSecond - startedAt
            );

            remainingPreparationSeconds = (int)Math.Max(
                0,
                (long)totalPreparation - elapsed
            );
        }

        var guests = new Dictionary<
            long,
            (int SeatNumber,
             string Gender,
             List<TableProductDetail> Products)
        >();

        // Read the first row and all remaining rows.
        do
        {
            if (reader.IsDBNull(11))
            {
                continue;
            }

            long guestId = reader.GetInt64(11);

            if (!guests.TryGetValue(
                    guestId,
                    out var guest))
            {
                guest = (
                    reader.GetInt32(12),
                    reader.GetString(13),
                    new List<TableProductDetail>()
                );

                guests.Add(guestId, guest);
            }

            if (!reader.IsDBNull(14))
{
    long itemId = reader.GetInt64(14);
    string itemName = reader.GetString(15);
    int quantity = reader.GetInt32(16);
    long unitPriceCents = reader.GetInt64(17);

    string? itemCode = reader.IsDBNull(18)
        ? null
        : reader.GetString(18);

    long lineTotalCents = checked(
        unitPriceCents * quantity
    );

    guest.Products.Add(
        new TableProductDetail(
            OrderItemId: itemId,
            ItemName: itemName,
            Quantity: quantity,
            UnitPriceCents: unitPriceCents,
            LineTotalCents: lineTotalCents,
            ItemCode: itemCode
        )
    );
}
        }
        while (await reader.ReadAsync(cancellationToken));

        var guestDetails = guests.Values
            .OrderBy(g => g.SeatNumber)
            .Select(g => new TableGuestDetail(
                g.SeatNumber,
                g.Gender,
                g.Products.ToArray()
            ))
            .ToArray();

        return new TableDetailSnapshot(
            TableId: tableId,
            TableNumber: tableNumber,
            FloorNumber: floorNumber,
            Status: tableStatus,
            TableSessionId: sessionId,
            GuestCount: guestCount,
            OrderId: orderId,
            TotalPriceCents: totalPriceCents,
            KitchenStatus: kitchenStatus,
            RemainingPreparationSeconds:
                remainingPreparationSeconds,
            Guests: guestDetails
        );
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;

namespace RestaurantOS.Services;

public sealed record FloorPlanGuestSnapshot(int SeatNumber, string Gender);

// Preserve the existing four-argument constructor and status API.
public sealed record FloorPlanTableSnapshot(
    long TableId,
    int TableNumber,
    int FloorNumber,
    TableDetailState Status)
{
    public long? TableSessionId { get; init; }
    public long? CleaningFinishesAtSimulationSecond { get; init; }
    public IReadOnlyList<FloorPlanGuestSnapshot> Guests { get; init; } =
        Array.Empty<FloorPlanGuestSnapshot>();
}

public sealed class FloorPlanTableService
{
    private readonly string _connectionString;

    public FloorPlanTableService(string? connectionString = null)
    {
        _connectionString = connectionString ?? DatabaseInitializer.ConnectionString;
    }

    public async Task<IReadOnlyList<FloorPlanTableSnapshot>> GetTablesAsync(
        CancellationToken cancellationToken = default)
    {
        var tables = new List<FloorPlanTableSnapshot>();
        var guestsByTable = new Dictionary<long, List<FloorPlanGuestSnapshot>>();

        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        // One read-only query for all tables. Cleaning keeps its session identity,
        // but never returns seated guests. No product joins or extra per-table reads.
        command.CommandText = """
            SELECT rt.TableId, rt.TableNumber, rt.FloorNumber, rt.Status,
                   ts.TableSessionId, sg.SeatNumber, sg.Gender,
                   tcc.CleaningFinishesAtSimulationSecond
            FROM RestaurantTables rt
            LEFT JOIN TableSessions ts
                ON ts.TableId = rt.TableId
                AND (
                    (rt.Status IN (1, 2) AND ts.EndedAtSimulationSecond IS NULL)
                    OR (rt.Status = 3 AND EXISTS (
                        SELECT 1
                        FROM TableCleaningCycles tcc
                        WHERE tcc.TableId = rt.TableId
                          AND tcc.TableSessionId = ts.TableSessionId
                          AND tcc.CompletedAtSimulationSecond IS NULL
                    ))
                )
            LEFT JOIN SessionGuests sg
                ON sg.TableSessionId = ts.TableSessionId
                AND rt.Status IN (1, 2)
            LEFT JOIN TableCleaningCycles tcc
                ON rt.Status = 3
                AND tcc.TableId = rt.TableId
                AND tcc.TableSessionId = ts.TableSessionId
                AND tcc.CompletedAtSimulationSecond IS NULL
            ORDER BY rt.TableNumber, rt.TableId, sg.SeatNumber;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            long tableId = reader.GetInt64(0);
            if (!guestsByTable.TryGetValue(tableId, out var guests))
            {
                guests = new List<FloorPlanGuestSnapshot>();
                guestsByTable.Add(tableId, guests);
                tables.Add(new FloorPlanTableSnapshot(
                    TableId: tableId,
                    TableNumber: reader.GetInt32(1),
                    FloorNumber: reader.GetInt32(2),
                    Status: (TableDetailState)reader.GetInt32(3))
                {
                    TableSessionId = reader.IsDBNull(4) ? null : reader.GetInt64(4),
                    CleaningFinishesAtSimulationSecond = reader.IsDBNull(7) ? null : reader.GetInt64(7)
                });
            }

            if (!reader.IsDBNull(5) && !reader.IsDBNull(6))
                guests.Add(new FloorPlanGuestSnapshot(reader.GetInt32(5), reader.GetString(6)));
        }

        // Publish immutable-by-convention snapshots, with guest order matching Detail.
        return tables.Select(table => table with
        {
            Guests = guestsByTable[table.TableId].ToArray()
        }).ToArray();
    }
}

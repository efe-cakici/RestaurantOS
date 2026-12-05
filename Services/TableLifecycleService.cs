
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;

namespace RestaurantOS.Services;

public sealed record TableLifecycleTickResult(
    int CleaningStartedCount,
    int CleaningCompletedCount
);

public sealed class TableLifecycleService
{
    private const int CleaningDurationSeconds = 30;

    private readonly string _connectionString;

    private readonly TableConsumptionTimingService
        _consumptionTiming = new();

    public TableLifecycleService(
        string? connectionString = null)
    {
        _connectionString =
            connectionString ?? DatabaseInitializer.ConnectionString;
    }

    public async Task<TableLifecycleTickResult> AdvanceAsync(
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

        // All lifecycle changes share one transaction.
        using var transaction = connection.BeginTransaction();

        var occupiedSessions =
            new List<(long SessionId, long TableId, long ServedAt)>();

        // Find occupied tables whose orders have been served.
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;

            command.CommandText = """
                SELECT
                    ts.TableSessionId,
                    ts.TableId,
                    kj.ServedAtSimulationSecond

                FROM TableSessions ts

                INNER JOIN RestaurantTables rt
                    ON rt.TableId = ts.TableId

                INNER JOIN Orders o
                    ON o.TableSessionId = ts.TableSessionId

                INNER JOIN KitchenJobs kj
                    ON kj.OrderId = o.OrderId

                WHERE rt.Status = 2
                  AND ts.EndedAtSimulationSecond IS NULL
                  AND kj.Status = 3

                ORDER BY ts.TableSessionId;
                """;

            await using var reader =
                await command.ExecuteReaderAsync(
                    cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                if (reader.IsDBNull(2))
                {
                    throw new InvalidOperationException(
                        "Served kitchen job has no ServedAt time.");
                }

                occupiedSessions.Add((
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    reader.GetInt64(2)
                ));
            }
        }

        int cleaningStartedCount = 0;

        // Determine when each occupied session should end.
        foreach (var session in occupiedSessions)
        {
            var consumptionItems =
                new List<(long SessionGuestId, int ConsumptionSeconds)>();

            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    SELECT
                        oi.SessionGuestId,
                        oi.ConsumptionSeconds

                    FROM OrderItems oi

                    INNER JOIN Orders o
                        ON o.OrderId = oi.OrderId

                    WHERE o.TableSessionId = $sessionId;
                    """;

                command.Parameters.AddWithValue(
                    "$sessionId", session.SessionId);

                await using var reader =
                    await command.ExecuteReaderAsync(
                        cancellationToken);

                while (await reader.ReadAsync(cancellationToken))
                {
                    consumptionItems.Add((
                        reader.GetInt64(0),
                        reader.GetInt32(1)
                    ));
                }
            }

            // Internal duration only. Never display it in UI.
            int consumptionSeconds =
                _consumptionTiming.CalculateSeconds(
                    consumptionItems);

            long cleaningStartAt = checked(
                session.ServedAt + consumptionSeconds
            );

            if (cleaningStartAt > simulationSecond)
            {
                continue;
            }

            long cleaningFinishAt = checked(
                cleaningStartAt + CleaningDurationSeconds
            );

            // The guests leave together when consumption ends.
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    UPDATE TableSessions
                    SET EndedAtSimulationSecond = $endedAt
                    WHERE TableSessionId = $sessionId
                      AND EndedAtSimulationSecond IS NULL;
                    """;

                command.Parameters.AddWithValue(
                    "$endedAt", cleaningStartAt);

                command.Parameters.AddWithValue(
                    "$sessionId", session.SessionId);

                int affected = await command.ExecuteNonQueryAsync(
                    cancellationToken);

                if (affected != 1)
                {
                    throw new InvalidOperationException(
                        "Cannot close the table session.");
                }
            }

            // Occupied -> Cleaning.
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    UPDATE RestaurantTables
                    SET Status = 3
                    WHERE TableId = $tableId
                      AND Status = 2;
                    """;

                command.Parameters.AddWithValue(
                    "$tableId", session.TableId);

                int affected = await command.ExecuteNonQueryAsync(
                    cancellationToken);

                if (affected != 1)
                {
                    throw new InvalidOperationException(
                        "Cannot start table cleaning.");
                }
            }

            // Persist the exact cleaning interval.
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    INSERT INTO TableCleaningCycles (
                        TableSessionId,
                        TableId,
                        CleaningStartedAtSimulationSecond,
                        CleaningFinishesAtSimulationSecond,
                        CompletedAtSimulationSecond
                    )
                    VALUES (
                        $sessionId,
                        $tableId,
                        $startAt,
                        $finishAt,
                        NULL
                    );
                    """;

                command.Parameters.AddWithValue(
                    "$sessionId", session.SessionId);

                command.Parameters.AddWithValue(
                    "$tableId", session.TableId);

                command.Parameters.AddWithValue(
                    "$startAt", cleaningStartAt);

                command.Parameters.AddWithValue(
                    "$finishAt", cleaningFinishAt);

                await command.ExecuteNonQueryAsync(
                    cancellationToken);
            }

            cleaningStartedCount++;
        }

        // Complete any cleaning cycles whose 30 seconds elapsed.
        var completedCycles =
            new List<(long SessionId, long TableId)>();

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;

            command.CommandText = """
                SELECT
                    TableSessionId,
                    TableId
                FROM TableCleaningCycles

                WHERE CompletedAtSimulationSecond IS NULL
                  AND CleaningFinishesAtSimulationSecond
                      <= $simulationSecond

                ORDER BY
                    CleaningFinishesAtSimulationSecond,
                    TableSessionId;
                """;

            command.Parameters.AddWithValue(
                "$simulationSecond", simulationSecond);

            await using var reader =
                await command.ExecuteReaderAsync(
                    cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                completedCycles.Add((
                    reader.GetInt64(0),
                    reader.GetInt64(1)
                ));
            }
        }

        int cleaningCompletedCount = 0;

        foreach (var cycle in completedCycles)
        {
            // Record the actual simulated completion second.
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    UPDATE TableCleaningCycles
                    SET CompletedAtSimulationSecond =
                        CleaningFinishesAtSimulationSecond

                    WHERE TableSessionId = $sessionId
                      AND CompletedAtSimulationSecond IS NULL;
                    """;

                command.Parameters.AddWithValue(
                    "$sessionId", cycle.SessionId);

                int affected = await command.ExecuteNonQueryAsync(
                    cancellationToken);

                if (affected != 1)
                {
                    throw new InvalidOperationException(
                        "Cannot complete the cleaning record.");
                }
            }

            // Cleaning -> Available.
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    UPDATE RestaurantTables
                    SET Status = 0
                    WHERE TableId = $tableId
                      AND Status = 3;
                    """;

                command.Parameters.AddWithValue(
                    "$tableId", cycle.TableId);

                int affected = await command.ExecuteNonQueryAsync(
                    cancellationToken);

                if (affected != 1)
                {
                    throw new InvalidOperationException(
                        "Cannot make the table available.");
                }
            }

            cleaningCompletedCount++;
        }

        await transaction.CommitAsync(cancellationToken);

        return new TableLifecycleTickResult(
            cleaningStartedCount,
            cleaningCompletedCount
        );
    }
}

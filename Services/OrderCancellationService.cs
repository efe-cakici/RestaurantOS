
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;

namespace RestaurantOS.Services;

public sealed class OrderCancellationService
{
    private readonly string _connectionString;

    public OrderCancellationService(
        string? connectionString = null)
    {
        _connectionString =
            connectionString ??
            DatabaseInitializer.ConnectionString;
    }

    public async Task CancelOrderAsync(
        long kitchenJobId,
        long simulationSecond,
        CancellationToken cancellationToken = default)
    {
        if (kitchenJobId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(kitchenJobId));
        }

        if (simulationSecond < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simulationSecond));
        }

        await using var connection =
            new SqliteConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        using var transaction =
            connection.BeginTransaction();

        // STEP 1: Validate and archive the cancelled kitchen job.

        const string archiveSql = """
            INSERT INTO OrderCancellations (
                OrderId,
                KitchenJobId,
                PreviousKitchenStatus,
                PreparationSpeedMultiplier,
                BasePreparationSeconds,
                TotalPreparationSeconds,
                QueuedAtSimulationSecond,
                StartedAtSimulationSecond,
                CancelledAtSimulationSecond
            )
            SELECT
                k.OrderId,
                k.KitchenJobId,
                k.Status,
                k.PreparationSpeedMultiplier,
                k.BasePreparationSeconds,
                k.TotalPreparationSeconds,
                k.QueuedAtSimulationSecond,
                k.StartedAtSimulationSecond,
                $now
            FROM KitchenJobs k
            JOIN Orders o
                ON o.OrderId = k.OrderId
            JOIN TableSessions s
                ON s.TableSessionId = o.TableSessionId
            JOIN RestaurantTables t
                ON t.TableId = s.TableId
            WHERE k.KitchenJobId = $job
                AND k.Status IN (0, 1)
                AND k.ReadyAtSimulationSecond IS NULL
                AND k.ServedAtSimulationSecond IS NULL
                AND s.EndedAtSimulationSecond IS NULL
                AND t.Status = 1
                AND k.QueuedAtSimulationSecond <= $now
                AND (
                    k.Status = 0
                    OR (
                        k.StartedAtSimulationSecond
                            IS NOT NULL
                        AND k.StartedAtSimulationSecond
                            <= $now
                        AND $now <
                            k.StartedAtSimulationSecond +
                            k.TotalPreparationSeconds
                    )
                )
                AND NOT EXISTS (
                    SELECT 1
                    FROM KitchenDeliverySchedules d
                    WHERE d.KitchenJobId =
                        k.KitchenJobId
                );
            """;

        int archived = await ExecuteAsync(
            connection,
            transaction,
            archiveSql,
            kitchenJobId,
            simulationSecond,
            cancellationToken);

        if (archived != 1)
        {
            throw new InvalidOperationException(
                "This order can no longer be cancelled.");
        }

        // STEP 2: Close the active table session.

        const string closeSessionSql = """
            UPDATE TableSessions
            SET EndedAtSimulationSecond = $now
            WHERE EndedAtSimulationSecond IS NULL
                AND TableSessionId = (
                    SELECT o.TableSessionId
                    FROM Orders o
                    JOIN OrderCancellations c
                        ON c.OrderId = o.OrderId
                    WHERE c.KitchenJobId = $job
                );
            """;

        int closed = await ExecuteAsync(
            connection,
            transaction,
            closeSessionSql,
            kitchenJobId,
            simulationSecond,
            cancellationToken);

        if (closed != 1)
        {
            throw new InvalidOperationException(
                "The table session could not be closed.");
        }

        // STEP 3: Make the restaurant table available.

        const string releaseTableSql = """
            UPDATE RestaurantTables
            SET Status = 0
            WHERE Status = 1
                AND TableId = (
                    SELECT s.TableId
                    FROM TableSessions s
                    JOIN Orders o
                        ON o.TableSessionId =
                            s.TableSessionId
                    JOIN OrderCancellations c
                        ON c.OrderId = o.OrderId
                    WHERE c.KitchenJobId = $job
                );
            """;

        int released = await ExecuteAsync(
            connection,
            transaction,
            releaseTableSql,
            kitchenJobId,
            simulationSecond,
            cancellationToken);

        if (released != 1)
        {
            throw new InvalidOperationException(
                "The restaurant table could not be released.");
        }

        // STEP 4: Remove the archived job from the kitchen queue.

        const string removeJobSql = """
            DELETE FROM KitchenJobs
            WHERE KitchenJobId = $job
                AND Status IN (0, 1);
            """;

        int removed = await ExecuteAsync(
            connection,
            transaction,
            removeJobSql,
            kitchenJobId,
            simulationSecond,
            cancellationToken);

        if (removed != 1)
        {
            throw new InvalidOperationException(
                "The kitchen job could not be removed.");
        }

        // All operations must succeed together.

        transaction.Commit();
    }

    private static async Task<int> ExecuteAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql,
        long kitchenJobId,
        long simulationSecond,
        CancellationToken cancellationToken)
    {
        await using var command =
            connection.CreateCommand();

        command.Transaction = transaction;

        command.CommandText = sql;

        command.Parameters.AddWithValue(
            "$job", kitchenJobId);

        command.Parameters.AddWithValue(
            "$now", simulationSecond);

        return await command.ExecuteNonQueryAsync(
            cancellationToken);
    }
}

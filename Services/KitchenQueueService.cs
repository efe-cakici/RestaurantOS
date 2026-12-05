
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;

namespace RestaurantOS.Services;

public sealed record KitchenPreparationSnapshot(
    long KitchenJobId,
    long OrderId,
    int TotalPreparationSeconds,
    int RemainingPreparationSeconds,
    long StartedAtSimulationSecond
);

public sealed class KitchenQueueService
{

private readonly string _connectionString;

public KitchenQueueService(string? connectionString = null)
{
    _connectionString =
        connectionString ?? DatabaseInitializer.ConnectionString;
}

    public async Task<long?> TryStartNextJobAsync(
        long simulationSecond,
        CancellationToken cancellationToken = default)
    {
        if (simulationSecond < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simulationSecond),
                "Simulation time cannot be negative.");
        }

        await using var connection = new SqliteConnection(
    _connectionString);

        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();

        command.CommandText = """
            UPDATE KitchenJobs
            SET
                Status = 1,
                StartedAtSimulationSecond = $currentSecond
            WHERE KitchenJobId = (
                SELECT KitchenJobId
                FROM KitchenJobs
                WHERE Status = 0
                AND StartedAtSimulationSecond IS NULL
                AND QueuedAtSimulationSecond <= $currentSecond
                ORDER BY
                    QueuedAtSimulationSecond ASC,
                    KitchenJobId ASC
                LIMIT 1
            )
            AND Status = 0
            AND NOT EXISTS (
                SELECT 1
                FROM KitchenJobs
                WHERE Status = 1
            )
            RETURNING KitchenJobId;
            """;

        command.Parameters.AddWithValue(
            "$currentSecond", simulationSecond);

        object? result = await command.ExecuteScalarAsync(
            cancellationToken);

        return result is long kitchenJobId
            ? kitchenJobId
            : null;
    }

public async Task<KitchenPreparationSnapshot?>
    GetActivePreparationAsync(
        long simulationSecond,
        CancellationToken cancellationToken = default)
{
    if (simulationSecond < 0)
    {
        throw new ArgumentOutOfRangeException(
            nameof(simulationSecond));
    }

    await using var connection = new SqliteConnection(
    _connectionString);

    await connection.OpenAsync(cancellationToken);

    await using var command = connection.CreateCommand();

    command.CommandText = """
        SELECT
            KitchenJobId,
            OrderId,
            TotalPreparationSeconds,
            StartedAtSimulationSecond
        FROM KitchenJobs
        WHERE Status = 1
        LIMIT 1;
        """;

    await using var reader =
        await command.ExecuteReaderAsync(cancellationToken);

    if (!await reader.ReadAsync(cancellationToken))
    {
        return null;
    }

    long kitchenJobId = reader.GetInt64(0);
    long orderId = reader.GetInt64(1);

    int totalSeconds = checked((int)reader.GetInt64(2));

    if (reader.IsDBNull(3))
    {
        throw new InvalidOperationException(
            "Preparing job has no start time.");
    }

    long startedAt = reader.GetInt64(3);

    if (startedAt > simulationSecond)
    {
        throw new InvalidOperationException(
            "Kitchen job start time is in the future.");
    }

    long elapsedSeconds = simulationSecond - startedAt;

    int remainingSeconds = checked((int)Math.Max(
        0L,
        (long)totalSeconds - elapsedSeconds
    ));

    return new KitchenPreparationSnapshot(
        kitchenJobId,
        orderId,
        totalSeconds,
        remainingSeconds,
        startedAt
    );
}

public async Task<int> AdvanceQueueAsync(
    long simulationSecond,
    CancellationToken cancellationToken = default)
{
    if (simulationSecond < 0)
        throw new ArgumentOutOfRangeException(
            nameof(simulationSecond));

    await using var connection = new SqliteConnection(
    _connectionString);

    await connection.OpenAsync(cancellationToken);

    using var transaction = connection.BeginTransaction();

    int completedJobs = 0;
    long? kitchenAvailableSince = null;

    while (true)
    {
        long? activeJobId = null;
        long startedAt = 0;
        long preparationSeconds = 0;

        // Find the currently preparing order.
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;

            command.CommandText = """
                SELECT
                    KitchenJobId,
                    StartedAtSimulationSecond,
                    TotalPreparationSeconds
                FROM KitchenJobs
                WHERE Status = 1
                LIMIT 1;
                """;

            await using var reader =
                await command.ExecuteReaderAsync(cancellationToken);

            if (await reader.ReadAsync(cancellationToken))
            {
                activeJobId = reader.GetInt64(0);

                if (reader.IsDBNull(1))
                    throw new InvalidOperationException(
                        "Preparing job has no start time.");

                startedAt = reader.GetInt64(1);
                preparationSeconds = reader.GetInt64(2);
            }
        }

        if (activeJobId.HasValue)
        {
            if (startedAt > simulationSecond)
                throw new InvalidOperationException(
                    "Preparation start time is in the future.");

            long finishedAt = checked(
                startedAt + preparationSeconds);

            // The active order is still being prepared.
            if (finishedAt > simulationSecond)
                break;

            // Preparation finished: mark the order Ready.
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    UPDATE KitchenJobs
                    SET
                        Status = 2,
                        ReadyAtSimulationSecond = $finishedAt
                    WHERE KitchenJobId = $jobId
                      AND Status = 1;
                    """;

                command.Parameters.AddWithValue(
                    "$finishedAt", finishedAt);

                command.Parameters.AddWithValue(
                    "$jobId", activeJobId.Value);

                int changed = await command.ExecuteNonQueryAsync(
                    cancellationToken);

                if (changed != 1)
                    throw new InvalidOperationException(
                        "Could not complete the Kitchen job.");
            }

            completedJobs++;
            kitchenAvailableSince = finishedAt;

            continue;
        }

        // No active preparation: find the oldest queued order.
        long? nextJobId = null;
        long queuedAt = 0;

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;

            command.CommandText = """
                SELECT
                    KitchenJobId,
                    QueuedAtSimulationSecond
                FROM KitchenJobs
                WHERE Status = 0
                  AND StartedAtSimulationSecond IS NULL
                  AND QueuedAtSimulationSecond <= $now
                ORDER BY
                    QueuedAtSimulationSecond,
                    KitchenJobId
                LIMIT 1;
                """;

            command.Parameters.AddWithValue(
                "$now", simulationSecond);

            await using var reader =
                await command.ExecuteReaderAsync(cancellationToken);

            if (await reader.ReadAsync(cancellationToken))
            {
                nextJobId = reader.GetInt64(0);
                queuedAt = reader.GetInt64(1);
            }
        }

        if (!nextJobId.HasValue)
            break;

        long nextStart = Math.Max(
            queuedAt,
            kitchenAvailableSince ?? simulationSecond);

        // Start the next order in FIFO order.
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;

            command.CommandText = """
                UPDATE KitchenJobs
                SET
                    Status = 1,
                    StartedAtSimulationSecond = $startedAt
                WHERE KitchenJobId = $jobId
                  AND Status = 0;
                """;

            command.Parameters.AddWithValue(
                "$startedAt", nextStart);

            command.Parameters.AddWithValue(
                "$jobId", nextJobId.Value);

            int changed = await command.ExecuteNonQueryAsync(
                cancellationToken);

            if (changed != 1)
                throw new InvalidOperationException(
                    "Could not start the next Kitchen job.");
        }

        kitchenAvailableSince = null;
    }

    transaction.Commit();

    return completedJobs;
}

public async Task MarkServedAsync(
    long kitchenJobId,
    long simulationSecond,
    CancellationToken cancellationToken = default)
{
    if (kitchenJobId <= 0)
        throw new ArgumentOutOfRangeException(
            nameof(kitchenJobId));

    if (simulationSecond < 0)
        throw new ArgumentOutOfRangeException(
            nameof(simulationSecond));

    await using var connection = new SqliteConnection(
    _connectionString);

    await connection.OpenAsync(cancellationToken);

    using var transaction = connection.BeginTransaction();

    // 1. Mark the Kitchen job as Served.
    await using (var command = connection.CreateCommand())
    {
        command.Transaction = transaction;

        command.CommandText = """
            UPDATE KitchenJobs AS k
            SET
                Status = 3,
                ServedAtSimulationSecond = $now
            WHERE k.KitchenJobId = $jobId
              AND k.Status = 2
              AND k.ReadyAtSimulationSecond IS NOT NULL
              AND k.ReadyAtSimulationSecond <= $now
              AND EXISTS (
                  SELECT 1
                  FROM Orders AS o
                  INNER JOIN TableSessions AS s
                      ON s.TableSessionId = o.TableSessionId
                  INNER JOIN RestaurantTables AS t
                      ON t.TableId = s.TableId
                  WHERE o.OrderId = k.OrderId
                    AND s.EndedAtSimulationSecond IS NULL
                    AND t.Status = 1
              );
            """;

        command.Parameters.AddWithValue(
            "$jobId", kitchenJobId);

        command.Parameters.AddWithValue(
            "$now", simulationSecond);

        int changed = await command.ExecuteNonQueryAsync(
            cancellationToken);

        if (changed != 1)
        {
            throw new InvalidOperationException(
                "Kitchen job is not Ready or its table " +
                "is not in Preparing state.");
        }
    }

    // 2. Change the table to Occupied.
    await using (var command = connection.CreateCommand())
    {
        command.Transaction = transaction;

        command.CommandText = """
            UPDATE RestaurantTables
            SET Status = 2
            WHERE Status = 1
              AND TableId = (
                  SELECT s.TableId
                  FROM KitchenJobs AS k
                  INNER JOIN Orders AS o
                      ON o.OrderId = k.OrderId
                  INNER JOIN TableSessions AS s
                      ON s.TableSessionId = o.TableSessionId
                  WHERE k.KitchenJobId = $jobId
                    AND k.Status = 3
                    AND s.EndedAtSimulationSecond IS NULL
              );
            """;

        command.Parameters.AddWithValue(
            "$jobId", kitchenJobId);

        int changed = await command.ExecuteNonQueryAsync(
            cancellationToken);

        if (changed != 1)
        {
            throw new InvalidOperationException(
                "Could not change the table to Occupied.");
        }
    }

    // Both changes must succeed together.
    transaction.Commit();
}

}

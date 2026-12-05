
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;
using RestaurantOS.Models;

namespace RestaurantOS.Services;

public sealed class KitchenJobRepository
{
    private readonly string _connectionString;

public KitchenJobRepository(string? connectionString = null)
{
    _connectionString =
        connectionString ?? DatabaseInitializer.ConnectionString;
}
    public async Task<List<KitchenJob>> GetOpenJobsAsync(
        CancellationToken cancellationToken = default)
    {
        var jobs = new List<KitchenJob>();

        await using var connection = new SqliteConnection(
    _connectionString
);

        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();

        command.CommandText = """
            SELECT
                KitchenJobId,
                OrderId,
                Status,
                PreparationSpeedMultiplier,
                BasePreparationSeconds,
                TotalPreparationSeconds,
                QueuedAtSimulationSecond,
                StartedAtSimulationSecond,
                ReadyAtSimulationSecond,
                ServedAtSimulationSecond
            FROM KitchenJobs
            WHERE Status != 3
            ORDER BY
                QueuedAtSimulationSecond,
                KitchenJobId;
            """;

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            var job = new KitchenJob
            {
                KitchenJobId = reader.GetInt64(0),
                OrderId = reader.GetInt64(1),

                Status = (KitchenJobStatus)reader.GetInt32(2),

                PreparationSpeedMultiplier = reader.GetInt32(3),
                BasePreparationSeconds = reader.GetInt32(4),
                TotalPreparationSeconds = reader.GetInt32(5),

                QueuedAtSimulationSecond = reader.GetInt64(6),

                StartedAtSimulationSecond =
                    reader.IsDBNull(7) ? null : reader.GetInt64(7),

                ReadyAtSimulationSecond =
                    reader.IsDBNull(8) ? null : reader.GetInt64(8),

                ServedAtSimulationSecond =
                    reader.IsDBNull(9) ? null : reader.GetInt64(9)
            };

            jobs.Add(job);
        }

        return jobs;
        
    }

public async Task<long> AddQueuedJobAsync(
    SqliteConnection connection,
    SqliteTransaction transaction,
    long orderId,
    PreparationTimingResult timing,
    int speedMultiplier,
    long queuedAtSimulationSecond,
    CancellationToken cancellationToken = default)
{
    ArgumentNullException.ThrowIfNull(connection);
    ArgumentNullException.ThrowIfNull(transaction);

    if (orderId <= 0)
        throw new ArgumentOutOfRangeException(nameof(orderId));

    if (speedMultiplier is not (1 or 10))
        throw new ArgumentOutOfRangeException(nameof(speedMultiplier));

    if (queuedAtSimulationSecond < 0)
        throw new ArgumentOutOfRangeException(
            nameof(queuedAtSimulationSecond));

    if (timing.BasePreparationSeconds < 0 ||
        timing.TotalPreparationSeconds < 0)
    {
        throw new ArgumentException(
            "Preparation seconds cannot be negative.");
    }

    int expectedTotal = checked((int)(
        ((long)timing.BasePreparationSeconds +
         speedMultiplier - 1) / speedMultiplier));

    if (timing.TotalPreparationSeconds != expectedTotal)
    {
        throw new ArgumentException(
            "Preparation timing values are inconsistent.");
    }

    if (transaction.Connection != connection)
    {
        throw new ArgumentException(
            "Transaction must belong to the supplied connection.");
    }

    await using var command = connection.CreateCommand();
    command.Transaction = transaction;

    command.CommandText = """
        INSERT INTO KitchenJobs (
            OrderId,
            Status,
            PreparationSpeedMultiplier,
            BasePreparationSeconds,
            TotalPreparationSeconds,
            QueuedAtSimulationSecond
        )
        VALUES (
            $orderId,
            0,
            $speed,
            $baseSeconds,
            $totalSeconds,
            $queuedAt
        )
        RETURNING KitchenJobId;
        """;

    command.Parameters.AddWithValue("$orderId", orderId);
    command.Parameters.AddWithValue("$speed", speedMultiplier);
    command.Parameters.AddWithValue(
        "$baseSeconds", timing.BasePreparationSeconds);
    command.Parameters.AddWithValue(
        "$totalSeconds", timing.TotalPreparationSeconds);
    command.Parameters.AddWithValue(
        "$queuedAt", queuedAtSimulationSecond);

    object? result =
        await command.ExecuteScalarAsync(cancellationToken);

    if (result is not long kitchenJobId)
    {
        throw new InvalidOperationException(
            "Kitchen job could not be created.");
    }

    return kitchenJobId;
}

}

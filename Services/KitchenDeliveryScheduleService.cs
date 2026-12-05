
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;

namespace RestaurantOS.Services;

public sealed class KitchenDeliveryScheduleService
{
    private readonly string _connectionString;
    private readonly int? _fallbackDeliverySeconds;

    public KitchenDeliveryScheduleService(
        string? connectionString = null,
        int? fallbackDeliverySeconds = null)
    {
        if (fallbackDeliverySeconds is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fallbackDeliverySeconds));
        }

        _connectionString =
            connectionString ?? DatabaseInitializer.ConnectionString;

        _fallbackDeliverySeconds = fallbackDeliverySeconds;
    }

    public async Task<int> EnsurePlansAsync(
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

        // SQLite serializes writers during this transaction.
        using var transaction = connection.BeginTransaction();

        long waiterAvailableAt = 0;

        // Find the latest existing delivery completion.
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;

            command.CommandText = """
                SELECT MAX(Value)
                FROM (
                    SELECT
                        MAX(DeliveryFinishesAtSimulationSecond)
                            AS Value
                    FROM KitchenDeliverySchedules

                    UNION ALL

                    SELECT
                        MAX(ServedAtSimulationSecond)
                            AS Value
                    FROM KitchenJobs
                    WHERE Status = 3
                );
                """;

            object? result =
                await command.ExecuteScalarAsync(cancellationToken);

            if (result != null && result != DBNull.Value)
            {
                waiterAvailableAt = Convert.ToInt64(result);
            }
        }

        var readyJobs =
            new List<(long JobId, long ReadyAt, int Duration)>();

        // Find Ready jobs without a persisted delivery plan.
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;

            command.CommandText = """
                SELECT
                    kj.KitchenJobId,
                    kj.ReadyAtSimulationSecond,
                    tds.DeliverySeconds
                FROM KitchenJobs kj

                INNER JOIN Orders o
                    ON o.OrderId = kj.OrderId

                INNER JOIN TableSessions ts
                    ON ts.TableSessionId = o.TableSessionId

                LEFT JOIN TableDeliverySettings tds
                    ON tds.TableId = ts.TableId

                LEFT JOIN KitchenDeliverySchedules kds
                    ON kds.KitchenJobId = kj.KitchenJobId

                WHERE kj.Status = 2
                  AND kds.KitchenJobId IS NULL

                ORDER BY
                    kj.ReadyAtSimulationSecond,
                    kj.KitchenJobId;
                """;

            await using var reader =
                await command.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                long jobId = reader.GetInt64(0);

                if (reader.IsDBNull(1))
                {
                    throw new InvalidOperationException(
                        $"Ready job {jobId} has no ReadyAt time.");
                }

                long readyAt = reader.GetInt64(1);

                if (readyAt > simulationSecond)
                {
                    continue;
                }

                int duration;

                if (!reader.IsDBNull(2))
                {
                    duration = reader.GetInt32(2);
                }
                else if (_fallbackDeliverySeconds.HasValue)
                {
                    duration = _fallbackDeliverySeconds.Value;
                }
                else
                {
                    throw new InvalidOperationException(
                        $"Job {jobId} has no delivery setting.");
                }

                if (duration <= 0)
                {
                    throw new InvalidOperationException(
                        $"Job {jobId} has an invalid duration.");
                }

                readyJobs.Add((jobId, readyAt, duration));
            }
        }

        int plannedCount = 0;

        // Persist plans in waiter availability order.
        foreach (var job in readyJobs)
        {
            long startAt = Math.Max(
                job.ReadyAt,
                waiterAvailableAt
            );

            long finishAt = checked(
                startAt + job.Duration
            );

            await using var command = connection.CreateCommand();

            command.Transaction = transaction;

            command.CommandText = """
                INSERT INTO KitchenDeliverySchedules (
                    KitchenJobId,
                    DeliveryStartedAtSimulationSecond,
                    DeliveryFinishesAtSimulationSecond,
                    DeliverySeconds
                )
                VALUES (
                    $jobId,
                    $startAt,
                    $finishAt,
                    $duration
                );
                """;

            command.Parameters.AddWithValue(
                "$jobId", job.JobId);

            command.Parameters.AddWithValue(
                "$startAt", startAt);

            command.Parameters.AddWithValue(
                "$finishAt", finishAt);

            command.Parameters.AddWithValue(
                "$duration", job.Duration);

            await command.ExecuteNonQueryAsync(
                cancellationToken);

            waiterAvailableAt = finishAt;
            plannedCount++;
        }

        await transaction.CommitAsync(cancellationToken);

        return plannedCount;
    }
}

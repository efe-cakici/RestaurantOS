
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;

namespace RestaurantOS.Services;

public sealed class KitchenDeliveryService
{
    private readonly string _connectionString;
    private readonly KitchenDeliveryScheduleService _scheduler;

    // Compatible with existing tests using fixed durations.
    public KitchenDeliveryService(
        int deliverySeconds,
        string? connectionString = null)
        : this(connectionString, (int?)deliverySeconds)
    {
    }

    // Production mode: use each table's delivery setting.
    public KitchenDeliveryService(
        string? connectionString = null)
        : this(connectionString, (int?)null)
    {
    }

    private KitchenDeliveryService(
        string? connectionString,
        int? fallbackDeliverySeconds)
    {
        if (fallbackDeliverySeconds is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fallbackDeliverySeconds));
        }

        _connectionString =
            connectionString ?? DatabaseInitializer.ConnectionString;

        _scheduler = new KitchenDeliveryScheduleService(
            _connectionString,
            fallbackDeliverySeconds
        );
    }

    public async Task<int> AdvanceDeliveriesAsync(
        long simulationSecond,
        CancellationToken cancellationToken = default)
    {
        if (simulationSecond < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simulationSecond));
        }

        // First persist delivery plans for Ready jobs.
        await _scheduler.EnsurePlansAsync(
            simulationSecond,
            cancellationToken
        );

        await using var connection =
            new SqliteConnection(_connectionString);

        await connection.OpenAsync(cancellationToken);

        // One transaction protects job and table state changes.
        using var transaction = connection.BeginTransaction();

        var dueDeliveries =
            new List<(long JobId, long TableId, long FinishAt)>();

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;

            command.CommandText = """
                SELECT
                    kj.KitchenJobId,
                    ts.TableId,
                    kds.DeliveryFinishesAtSimulationSecond
                FROM KitchenDeliverySchedules kds

                INNER JOIN KitchenJobs kj
                    ON kj.KitchenJobId = kds.KitchenJobId

                INNER JOIN Orders o
                    ON o.OrderId = kj.OrderId

                INNER JOIN TableSessions ts
                    ON ts.TableSessionId = o.TableSessionId

                WHERE kj.Status = 2
                  AND kds.DeliveryFinishesAtSimulationSecond
                      <= $simulationSecond

                ORDER BY
                    kds.DeliveryFinishesAtSimulationSecond,
                    kj.KitchenJobId;
                """;

            command.Parameters.AddWithValue(
                "$simulationSecond",
                simulationSecond
            );

            await using var reader =
                await command.ExecuteReaderAsync(
                    cancellationToken
                );

            while (await reader.ReadAsync(cancellationToken))
            {
                dueDeliveries.Add((
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    reader.GetInt64(2)
                ));
            }
        }

        int deliveredCount = 0;

        foreach (var delivery in dueDeliveries)
        {
            // Mark the kitchen job as Served.
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    UPDATE KitchenJobs
                    SET
                        Status = 3,
                        ServedAtSimulationSecond = $finishAt
                    WHERE KitchenJobId = $jobId
                      AND Status = 2
                      AND ReadyAtSimulationSecond <= $finishAt;
                    """;

                command.Parameters.AddWithValue(
                    "$jobId",
                    delivery.JobId
                );

                command.Parameters.AddWithValue(
                    "$finishAt",
                    delivery.FinishAt
                );

                int affectedRows =
                    await command.ExecuteNonQueryAsync(
                        cancellationToken
                    );

                if (affectedRows != 1)
                {
                    throw new InvalidOperationException(
                        $"Cannot serve kitchen job {delivery.JobId}."
                    );
                }
            }

            // Move the target table to Occupied.
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    UPDATE RestaurantTables
                    SET Status = 2
                    WHERE TableId = $tableId
                      AND Status = 1;
                    """;

                command.Parameters.AddWithValue(
                    "$tableId",
                    delivery.TableId
                );

                int affectedRows =
                    await command.ExecuteNonQueryAsync(
                        cancellationToken
                    );

                if (affectedRows != 1)
                {
                    throw new InvalidOperationException(
                        $"Cannot occupy table {delivery.TableId}."
                    );
                }
            }

            deliveredCount++;
        }

        await transaction.CommitAsync(cancellationToken);

        return deliveredCount;
    }
}

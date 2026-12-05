using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;

namespace RestaurantOS.Services;

public sealed record FloorPlanServiceSnapshot(
    IReadOnlyList<long?> SlotJobs,
    long? ActiveJobId,
    FloorPlanWaiterPlacement? WaiterPose);

// Visual projection only. The persisted delivery scheduler remains authoritative.
// Calls are serialized by MainWindow's existing save gate.
public sealed class FloorPlanServiceStateService
{
    private readonly string _connectionString;
    private readonly long?[] _slotJobs = new long?[3];

    private sealed record DeliveryJob(
        long JobId, int TableNumber, int FloorNumber,
        long ReadyAt, long StartAt, long FinishAt)
    {
        public long PickupEndsAt => StartAt + Math.Min(2L,
            Math.Max(0L, (FinishAt - StartAt) / 2));
    }

    public FloorPlanServiceStateService(string? connectionString = null)
    {
        _connectionString = connectionString ?? DatabaseInitializer.ConnectionString;
    }

    public async Task<FloorPlanServiceSnapshot> GetSnapshotAsync(
        long simulationSecond, CancellationToken cancellationToken = default)
    {
        if (simulationSecond < 0)
            throw new ArgumentOutOfRangeException(nameof(simulationSecond));

        var jobs = new List<DeliveryJob>();
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT kj.KitchenJobId, rt.TableNumber, rt.FloorNumber,
                   kj.ReadyAtSimulationSecond,
                   kds.DeliveryStartedAtSimulationSecond,
                   kds.DeliveryFinishesAtSimulationSecond
            FROM KitchenJobs kj
            INNER JOIN KitchenDeliverySchedules kds
                ON kds.KitchenJobId = kj.KitchenJobId
            INNER JOIN Orders o ON o.OrderId = kj.OrderId
            INNER JOIN TableSessions ts ON ts.TableSessionId = o.TableSessionId
            INNER JOIN RestaurantTables rt ON rt.TableId = ts.TableId
            WHERE kj.Status = 2
              AND ts.EndedAtSimulationSecond IS NULL
              AND kj.ReadyAtSimulationSecond <= $now
              AND kds.DeliveryFinishesAtSimulationSecond > $now
            ORDER BY kj.ReadyAtSimulationSecond, kj.KitchenJobId;
            """;
        command.Parameters.AddWithValue("$now", simulationSecond);
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                jobs.Add(new DeliveryJob(reader.GetInt64(0), reader.GetInt32(1),
                    reader.GetInt32(2), reader.GetInt64(3), reader.GetInt64(4),
                    reader.GetInt64(5)));
            }
        }

        // Keep each waiting tray in its assigned slot until its pickup ends.
        // New orders occupy the first vacant slot in FIFO order.
        var candidates = jobs.Where(j => simulationSecond < j.PickupEndsAt).ToList();
        var candidateIds = new HashSet<long>(candidates.Select(j => j.JobId));
        for (int i = 0; i < _slotJobs.Length; i++)
            if (_slotJobs[i] is long jobId && !candidateIds.Contains(jobId))
                _slotJobs[i] = null;

        foreach (var job in candidates)
        {
            if (Array.IndexOf(_slotJobs, (long?)job.JobId) >= 0) continue;
            int freeSlot = Array.IndexOf(_slotJobs, (long?)null);
            if (freeSlot < 0) break;
            _slotJobs[freeSlot] = job.JobId;
        }

        var active = jobs.FirstOrDefault(j => j.StartAt <= simulationSecond &&
                                             simulationSecond < j.FinishAt);
        FloorPlanWaiterPlacement? pose = null;
        if (active != null)
        {
            long elapsed = simulationSecond - active.StartAt;
            long remaining = active.FinishAt - simulationSecond;
            if (simulationSecond < active.PickupEndsAt)
            {
                int slot = Array.IndexOf(_slotJobs, (long?)active.JobId);
                if (slot >= 0) pose = FloorPlanWaiterLayout.Pickups[slot];
            }
            else if (remaining <= 2)
            {
                if (FloorPlanWaiterLayout.Deliveries.TryGetValue(active.TableNumber,
                    out var deliveryPose)) pose = deliveryPose;
            }
            else if (active.FloorNumber == 2 && elapsed >= 3 && remaining > 3)
            {
                pose = FloorPlanWaiterLayout.Stairs;
            }
        }

        return new FloorPlanServiceSnapshot(
            Array.AsReadOnly((long?[])_slotJobs.Clone()), active?.JobId, pose);
    }
}

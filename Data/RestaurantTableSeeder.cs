
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace RestaurantOS.Data;

public static class RestaurantTableSeeder
{
    private sealed record TableSeed(
        long TableId,
        int TableNumber,
        int FloorNumber,
        int DeliverySeconds
    );

    // Fixed restaurant layout: 13 tables.
    private static readonly TableSeed[] InitialTables =
    {
        // Floor 1 - Near kitchen (4 seconds)
        new(1, 1, 1, 4),
        new(2, 2, 1, 4),
        new(3, 3, 1, 4),

        // Floor 1 - Far from kitchen (6 seconds)
        new(4, 4, 1, 6),
        new(5, 5, 1, 6),
        new(6, 6, 1, 6),
        new(7, 7, 1, 6),

        // Floor 2 - All tables (9 seconds)
        new(8, 8, 2, 9),
        new(9, 9, 2, 9),
        new(10, 10, 2, 9),
        new(11, 11, 2, 9),
        new(12, 12, 2, 9),
        new(13, 13, 2, 9)
    };

    public static async Task SeedAsync(
        string? connectionString = null,
        CancellationToken cancellationToken = default)
    {
        string cs = connectionString
            ?? DatabaseInitializer.ConnectionString;

        await using var connection =
            new SqliteConnection(cs);

        await connection.OpenAsync(cancellationToken);

        // All inserts must succeed together.
        using var transaction = connection.BeginTransaction();

        foreach (var table in InitialTables)
        {
            bool tableExists = false;

            // Check both ID and visible table number.
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    SELECT
                        TableId,
                        TableNumber,
                        FloorNumber
                    FROM RestaurantTables
                    WHERE TableId = $id
                       OR TableNumber = $number;
                    """;

                command.Parameters.AddWithValue(
                    "$id", table.TableId);

                command.Parameters.AddWithValue(
                    "$number", table.TableNumber);

                await using var reader =
                    await command.ExecuteReaderAsync(
                        cancellationToken);

                while (await reader.ReadAsync(
                    cancellationToken))
                {
                    long existingId = reader.GetInt64(0);
                    int existingNumber = reader.GetInt32(1);
                    int existingFloor = reader.GetInt32(2);

                    // Never silently overwrite real data.
                    if (existingId != table.TableId ||
                        existingNumber != table.TableNumber ||
                        existingFloor != table.FloorNumber)
                    {
                        throw new InvalidOperationException(
                            $"Table {table.TableNumber} conflicts " +
                            "with an existing database record.");
                    }

                    tableExists = true;
                }
            }

            // Insert only missing tables.
            if (!tableExists)
            {
                using var command = connection.CreateCommand();

                command.Transaction = transaction;

                command.CommandText = """
                    INSERT INTO RestaurantTables
                        (
                            TableId,
                            TableNumber,
                            FloorNumber,
                            Status
                        )
                    VALUES
                        (
                            $id,
                            $number,
                            $floor,
                            0
                        );
                    """;

                command.Parameters.AddWithValue(
                    "$id", table.TableId);

                command.Parameters.AddWithValue(
                    "$number", table.TableNumber);

                command.Parameters.AddWithValue(
                    "$floor", table.FloorNumber);

                await command.ExecuteNonQueryAsync(
                    cancellationToken);
            }

            // Check existing delivery settings.
            int? existingDeliverySeconds = null;

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;

                command.CommandText = """
                    SELECT DeliverySeconds
                    FROM TableDeliverySettings
                    WHERE TableId = $id;
                    """;

                command.Parameters.AddWithValue(
                    "$id", table.TableId);

                object? result =
                    await command.ExecuteScalarAsync(
                        cancellationToken);

                if (result != null &&
                    result != DBNull.Value)
                {
                    existingDeliverySeconds =
                        Convert.ToInt32(result);
                }
            }

            // Insert the delivery duration if missing.
            if (existingDeliverySeconds is null)
            {
                using var command = connection.CreateCommand();

                command.Transaction = transaction;

                command.CommandText = """
                    INSERT INTO TableDeliverySettings
                        (TableId, DeliverySeconds)
                    VALUES
                        ($id, $seconds);
                    """;

                command.Parameters.AddWithValue(
                    "$id", table.TableId);

                command.Parameters.AddWithValue(
                    "$seconds", table.DeliverySeconds);

                await command.ExecuteNonQueryAsync(
                    cancellationToken);
            }
            else if (existingDeliverySeconds.Value !=
                     table.DeliverySeconds)
            {
                throw new InvalidOperationException(
                    $"Table {table.TableNumber} has a " +
                    "conflicting delivery duration.");
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }
}

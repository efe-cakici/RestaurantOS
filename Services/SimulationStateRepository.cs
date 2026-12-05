
using System;
using System.Data;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;
using RestaurantOS.Models;

namespace RestaurantOS.Services;

public sealed class SimulationStateRepository
{
    // Load the saved simulation time from SQLite.
    public async Task<SimulationState> LoadAsync(
        CancellationToken cancellationToken = default)
    {
        const string query = """
            SELECT
                SimulationStateId,
                TotalElapsedSeconds,
                LastSavedAtUtc
            FROM SimulationState
            WHERE SimulationStateId = 1;
            """;

        await using var connection =
            new SqliteConnection(
                DatabaseInitializer.ConnectionString
            );

        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = query;

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException(
                "Simulation state record was not found."
            );
        }

        return new SimulationState
        {
            SimulationStateId =
                checked((byte)reader.GetInt64(0)),

            TotalElapsedSeconds = reader.GetInt64(1),

            LastSavedAtUtc = DateTime.Parse(
                reader.GetString(2),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal |
                DateTimeStyles.AdjustToUniversal
            )
        };
    }

    // Save the current simulation time to SQLite.
    public async Task SaveAsync(
        long totalElapsedSeconds,
        CancellationToken cancellationToken = default)
    {
        if (totalElapsedSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(totalElapsedSeconds)
            );
        }

        const string query = """
            UPDATE SimulationState
            SET
                TotalElapsedSeconds = $elapsed,
                LastSavedAtUtc =
                    strftime('%Y-%m-%dT%H:%M:%SZ', 'now')
            WHERE SimulationStateId = 1
              AND TotalElapsedSeconds <= $elapsed;
            """;

        await using var connection =
            new SqliteConnection(
                DatabaseInitializer.ConnectionString
            );

        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();

        command.CommandText = query;

        command.Parameters.Add(
            "$elapsed",
            SqliteType.Integer
        ).Value = totalElapsedSeconds;

        int affectedRows =
            await command.ExecuteNonQueryAsync(cancellationToken);

        if (affectedRows != 1)
        {
            throw new InvalidOperationException(
                "Simulation state could not be saved. " +
                "The record is missing or contains a newer time."
            );
        }
    }
}

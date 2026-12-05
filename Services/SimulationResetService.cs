using System;
using System.IO;
using Microsoft.Data.Sqlite;

namespace RestaurantOS.Services;

public sealed class SimulationResetService
{
    // This method only edits a private copy of the verified safety backup.
    public string PrepareReset(string safetyBackup)
    {
        string stage = DatabaseBackupService.NewStagePath();
        try
        {
            DatabaseBackupService.CreateVerifiedCopy(safetyBackup, stage);
            using (var connection = DatabaseBackupService.Open(stage, SqliteOpenMode.ReadWrite))
            using (var transaction = connection.BeginTransaction())
            {
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    DELETE FROM KitchenDeliverySchedules;
                    DELETE FROM TableCleaningCycles;
                    DELETE FROM OrderCancellations;
                    DELETE FROM KitchenJobs;
                    DELETE FROM OrderItems;
                    DELETE FROM SessionGuests;
                    DELETE FROM Orders;
                    DELETE FROM TableSessions;
                    UPDATE RestaurantTables SET Status=0;
                    UPDATE SimulationState SET TotalElapsedSeconds=0,
                        LastSavedAtUtc=strftime('%Y-%m-%dT%H:%M:%SZ','now')
                        WHERE SimulationStateId=1;
                    DELETE FROM sqlite_sequence WHERE name IN
                        ('TableSessions','Orders','SessionGuests','OrderItems','KitchenJobs');
                    """;
                command.ExecuteNonQuery();
                transaction.Commit();
            }
            DatabaseBackupService.Validate(stage);
            DatabaseBackupService.VerifyCompatible(safetyBackup, stage);
            using (var connection = DatabaseBackupService.Open(stage, SqliteOpenMode.ReadOnly))
            {
                if (DatabaseBackupService.Count(connection, "SELECT TotalElapsedSeconds FROM SimulationState WHERE SimulationStateId=1;") != 0 ||
                    DatabaseBackupService.Count(connection, "SELECT COUNT(*) FROM RestaurantTables WHERE Status<>0;") != 0)
                    throw new InvalidDataException("Reset verification failed.");
                foreach (string table in new[] { "KitchenDeliverySchedules", "TableCleaningCycles", "OrderCancellations", "KitchenJobs", "OrderItems", "SessionGuests", "Orders", "TableSessions" })
                    if (DatabaseBackupService.Count(connection, "SELECT COUNT(*) FROM " + table + ";") != 0)
                        throw new InvalidDataException("Reset did not clear " + table + ".");
            }
            return stage;
        }
        catch { DatabaseBackupService.DeleteTemporary(stage); throw; }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;

namespace RestaurantOS.Services;

public enum DatabaseAction { Backup, Restore, Reset }

// All calls involving the live database must run under MainWindow's save gate.
// Never copy a live SQLite file with File.Copy: committed WAL pages may be missing.
public sealed class DatabaseBackupService
{
    public static string BackupDirectory => Path.Combine(
        Path.GetDirectoryName(DatabaseInitializer.DatabasePath)!, "Backups");

    private static readonly string[] ExpectedTables =
    {
        "Categories", "KitchenDeliverySchedules", "KitchenJobs", "MenuItems",
        "OrderCancellations", "OrderItems", "Orders", "RestaurantTables",
        "SessionGuests", "SimulationState", "TableCleaningCycles",
        "TableDeliverySettings", "TableSessions"
    };

    internal static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path), Mode = mode,
            ForeignKeys = true, Pooling = false, DefaultTimeout = 10
        }.ToString());
        try
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA trusted_schema = OFF;";
            command.ExecuteNonQuery();
            return connection;
        }
        catch { connection.Dispose(); throw; }
    }

    internal static long Count(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private static string[] Rows(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            var values = new string[reader.FieldCount];
            for (int i = 0; i < values.Length; i++)
                values[i] = reader.IsDBNull(i) ? "<NULL>" : reader.GetString(i);
            rows.Add(System.Text.Json.JsonSerializer.Serialize(values));
        }
        return rows.ToArray();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    internal static void Validate(string path)
    {
        using var connection = Open(path, SqliteOpenMode.ReadOnly);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name;";
        using (var reader = command.ExecuteReader())
        {
            var names = new List<string>();
            while (reader.Read()) names.Add(reader.GetString(0));
            Require(names.SequenceEqual(ExpectedTables, StringComparer.Ordinal),
                "The file does not have the current RestaurantOS table schema.");
        }
        command.CommandText = "PRAGMA integrity_check;";
        using (var reader = command.ExecuteReader())
        {
            Require(reader.Read() && reader.GetString(0) == "ok" && !reader.Read(),
                "SQLite integrity check failed.");
        }
        command.CommandText = "PRAGMA foreign_key_check;";
        using (var reader = command.ExecuteReader())
            Require(!reader.Read(), "The database contains invalid foreign keys.");

        Require(Count(connection, "SELECT COUNT(*) FROM SimulationState WHERE SimulationStateId=1 AND TotalElapsedSeconds>=0 AND datetime(LastSavedAtUtc) IS NOT NULL;") == 1,
            "Simulation state is invalid.");
        Require(Count(connection, "SELECT COUNT(*) FROM Categories;") == 4 &&
                Count(connection, "SELECT COUNT(*) FROM MenuItems;") == 72,
            "The menu must contain the original four categories and 72 products.");
        foreach (var entry in new[] { ("MC",20,10), ("ST",20,10), ("BV",16,8), ("DS",16,8) })
        {
            using var category = connection.CreateCommand();
            category.CommandText = "SELECT COUNT(*), COALESCE(SUM(m.IsActive),0) FROM MenuItems m JOIN Categories c ON c.CategoryId=m.CategoryId WHERE c.CategoryCode=$code;";
            category.Parameters.AddWithValue("$code", entry.Item1);
            using var reader = category.ExecuteReader();
            Require(reader.Read() && reader.GetInt64(0) == entry.Item2 && reader.GetInt64(1) >= entry.Item3,
                "Menu category counts or minimum active limits are invalid.");
        }
        Require(Count(connection, "SELECT COUNT(*) FROM RestaurantTables;") == 13 &&
                Count(connection, "SELECT COUNT(*) FROM TableDeliverySettings;") == 13,
            "The restaurant table layout is incomplete.");
        // Historical orders have exactly one kitchen job or one cancellation record.
        Require(Count(connection, """
            SELECT COUNT(*) FROM Orders o
            WHERE (SELECT COUNT(*) FROM KitchenJobs k WHERE k.OrderId=o.OrderId)
                + (SELECT COUNT(*) FROM OrderCancellations c WHERE c.OrderId=o.OrderId) <> 1;
            """) == 0, "Order history is inconsistent.");
        Require(Count(connection, """
            SELECT COUNT(*) FROM TableSessions s
            WHERE s.GuestCount <> (SELECT COUNT(*) FROM SessionGuests g WHERE g.TableSessionId=s.TableSessionId)
            OR (SELECT COUNT(*) FROM Orders o WHERE o.TableSessionId=s.TableSessionId) <> 1;
            """) == 0, "Guest or session history is inconsistent.");
        Require(Count(connection, """
            SELECT COUNT(*) FROM Orders o
            WHERE o.TotalPriceCents <> COALESCE((SELECT SUM(i.Quantity*i.UnitPriceCents)
                FROM OrderItems i WHERE i.OrderId=o.OrderId),0);
            """) == 0, "Order totals are inconsistent.");
        Require(Count(connection, """
            SELECT COUNT(*) FROM Orders o WHERE o.PlacedAtSimulationSecond >
                (SELECT TotalElapsedSeconds FROM SimulationState WHERE SimulationStateId=1);
            """) == 0, "Order timestamps exceed the saved simulation time.");
    }

    internal static void VerifyCompatible(string reference, string candidate)
    {
        using var a = Open(reference, SqliteOpenMode.ReadOnly);
        using var b = Open(candidate, SqliteOpenMode.ReadOnly);
        // Deliberately conservative: only backups with the same schema revision.
        string[] queries =
        {
            "SELECT type,name,tbl_name,COALESCE(sql,'') FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY type,name;",
            "SELECT CAST(CategoryId AS TEXT),CategoryCode FROM Categories ORDER BY CategoryId;",
            "SELECT CAST(MenuItemId AS TEXT),CAST(CategoryId AS TEXT),ItemCode FROM MenuItems ORDER BY MenuItemId;",
            "SELECT CAST(TableId AS TEXT),CAST(TableNumber AS TEXT),CAST(FloorNumber AS TEXT) FROM RestaurantTables ORDER BY TableId;",
            "SELECT CAST(TableId AS TEXT),CAST(DeliverySeconds AS TEXT) FROM TableDeliverySettings ORDER BY TableId;"
        };
        foreach (string sql in queries)
            Require(Rows(a, sql).SequenceEqual(Rows(b, sql), StringComparer.Ordinal),
                "Backup schema, catalog IDs or restaurant layout do not match this installation.");
    }

    private static void ReserveNewFile(string path)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
    }

    internal static void DeleteTemporary(string? path)
    {
        if (path == null) return;
        foreach (string suffix in new[] { "", "-wal", "-shm", "-journal" })
        {
            try { File.Delete(path + suffix); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static string NewStagePath() => Path.Combine(
        Path.GetDirectoryName(DatabaseInitializer.DatabasePath)!,
        "maintenance-" + Guid.NewGuid().ToString("N") + ".tmp.db");

    // Source is read-only; the output is a new private temporary file.
    internal static void CreateVerifiedCopy(string source, string destination)
    {
        ReserveNewFile(destination); // never overwrite any existing file
        try
        {
            using (var from = Open(source, SqliteOpenMode.ReadOnly))
            using (var to = Open(destination, SqliteOpenMode.ReadWrite))
            {
                from.BackupDatabase(to);
                using var command = to.CreateCommand();
                command.CommandText = "PRAGMA journal_mode=DELETE;";
                Require(string.Equals(Convert.ToString(command.ExecuteScalar()), "delete", StringComparison.OrdinalIgnoreCase),
                    "The backup could not be finalized as a standalone file.");
            }
            Validate(destination);
        }
        catch { DeleteTemporary(destination); throw; }
    }

    public string CreateBackup(string destination)
    {
        destination = Path.GetFullPath(destination);
        Require(!string.Equals(destination, Path.GetFullPath(DatabaseInitializer.DatabasePath), StringComparison.OrdinalIgnoreCase),
            "The active database cannot be selected as a backup destination.");
        foreach (string suffix in new[] { "", "-wal", "-shm", "-journal" })
            Require(!File.Exists(destination + suffix), "Choose a new backup filename; existing files are never overwritten.");
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, ".restaurantos-" + Guid.NewGuid().ToString("N") + ".tmp.db");
        try
        {
            CreateVerifiedCopy(DatabaseInitializer.DatabasePath, temp);
            File.Move(temp, destination); // no overwrite, even if another file appeared
            return destination;
        }
        finally { DeleteTemporary(temp); }
    }

    public string CreateSafetyBackup(string operation)
    {
        Directory.CreateDirectory(BackupDirectory);
        return CreateBackup(Path.Combine(BackupDirectory,
            $"Before_{operation}_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.db"));
    }

    public string PrepareRestore(string source)
    {
        Require(!string.Equals(Path.GetFullPath(source), Path.GetFullPath(DatabaseInitializer.DatabasePath), StringComparison.OrdinalIgnoreCase),
            "Select a backup, not the active database.");
        string stage = NewStagePath();
        try
        {
            // Compare schema before copying arbitrary input, then verify the staged snapshot again.
            VerifyCompatible(DatabaseInitializer.DatabasePath, source);
            CreateVerifiedCopy(source, stage);
            VerifyCompatible(DatabaseInitializer.DatabasePath, stage);
            return stage;
        }
        catch { DeleteTemporary(stage); throw; }
    }

    // SQLite backup API replaces the destination in a database transaction.
    // No raw file replacement, WAL deletion, or schema initializer on the live data.
    public void ApplyStaged(string stage)
    {
        Validate(stage);
        VerifyCompatible(DatabaseInitializer.DatabasePath, stage);
        using var from = Open(stage, SqliteOpenMode.ReadOnly);
        using var to = Open(DatabaseInitializer.DatabasePath, SqliteOpenMode.ReadWrite);
        from.BackupDatabase(to);
    }
}

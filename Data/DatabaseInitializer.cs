
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace RestaurantOS.Data;

public static class DatabaseInitializer
{
    // Each Windows user has a separate database.
    public static string DatabasePath { get; } =
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData
            ),
            "RestaurantOS",
            "restaurantos.db"
        );

    // SQLite connection settings
    public static string ConnectionString =>
        new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true
        }.ToString();

    
public static async Task InitializeAsync(
    string? connectionString = null,
    CancellationToken cancellationToken = default)

    {
        // Create the database directory if missing.
        string directory = Path.GetDirectoryName(DatabasePath)!;
        Directory.CreateDirectory(directory);

        await using var connection =
            new SqliteConnection(connectionString ?? ConnectionString);

        await connection.OpenAsync(cancellationToken);

        // Initial simulation table
        const string sql = """
            CREATE TABLE IF NOT EXISTS SimulationState
            (
                SimulationStateId INTEGER NOT NULL
                    PRIMARY KEY
                    CHECK (SimulationStateId = 1),

                TotalElapsedSeconds INTEGER NOT NULL
                    DEFAULT 0
                    CHECK (TotalElapsedSeconds >= 0),

                LastSavedAtUtc TEXT NOT NULL
                    DEFAULT (
                        strftime('%Y-%m-%dT%H:%M:%SZ', 'now')
                    )
            );

            INSERT OR IGNORE INTO SimulationState
            (
                SimulationStateId,
                TotalElapsedSeconds
            )
            VALUES (1, 0);
            """;

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        await command.ExecuteNonQueryAsync(cancellationToken);

        // Create SQLite menu tables.
        const string menuSchemaSql = """
            CREATE TABLE IF NOT EXISTS Categories
            (
                CategoryId INTEGER PRIMARY KEY,

                CategoryCode TEXT NOT NULL UNIQUE,

                CategoryName TEXT NOT NULL,

                DisplayOrder INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS MenuItems
            (
                MenuItemId INTEGER PRIMARY KEY,

                CategoryId INTEGER NOT NULL,

                ItemCode TEXT NOT NULL UNIQUE,

                NameEn TEXT NOT NULL,

                NameTr TEXT NOT NULL,

                PriceCents INTEGER NOT NULL
                    CHECK (PriceCents >= 0),

                PreparationSeconds INTEGER NOT NULL
                    CHECK (PreparationSeconds >= 0),

                ConsumptionSeconds INTEGER NOT NULL
                    CHECK (ConsumptionSeconds >= 0),

                IsActive INTEGER NOT NULL DEFAULT 1
                    CHECK (IsActive IN (0, 1)),

                DisplayOrder INTEGER NOT NULL,

                ImagePath TEXT,

                CreatedAtUtc TEXT NOT NULL
                    DEFAULT CURRENT_TIMESTAMP,

                FOREIGN KEY (CategoryId)
                    REFERENCES Categories(CategoryId)
                    ON DELETE RESTRICT
            );

            CREATE INDEX IF NOT EXISTS
                IX_MenuItems_CategoryId
                ON MenuItems(CategoryId);
            """;

        await using var menuCommand =
            connection.CreateCommand();

        menuCommand.CommandText = menuSchemaSql;

        await menuCommand.ExecuteNonQueryAsync(
            cancellationToken
        );

using (var orderSchemaCommand = connection.CreateCommand())
{
    orderSchemaCommand.CommandText = """
        CREATE TABLE IF NOT EXISTS RestaurantTables (
            TableId INTEGER PRIMARY KEY,
            TableNumber INTEGER NOT NULL UNIQUE
                CHECK (TableNumber > 0),
            FloorNumber INTEGER NOT NULL
                CHECK (FloorNumber IN (1, 2)),
            Status INTEGER NOT NULL DEFAULT 0
                CHECK (Status IN (0, 1, 2, 3))
        );

        CREATE TABLE IF NOT EXISTS TableSessions (
            TableSessionId INTEGER PRIMARY KEY AUTOINCREMENT,
            TableId INTEGER NOT NULL,
            GuestCount INTEGER NOT NULL
                CHECK (GuestCount BETWEEN 1 AND 4),
            StartedAtSimulationSecond INTEGER NOT NULL
                CHECK (StartedAtSimulationSecond >= 0),
            EndedAtSimulationSecond INTEGER,
            FOREIGN KEY (TableId)
                REFERENCES RestaurantTables(TableId)
                ON DELETE RESTRICT
        );

        CREATE UNIQUE INDEX IF NOT EXISTS
            UX_TableSessions_ActiveTable
        ON TableSessions(TableId)
        WHERE EndedAtSimulationSecond IS NULL;

        CREATE TABLE IF NOT EXISTS Orders (
            OrderId INTEGER PRIMARY KEY AUTOINCREMENT,
            TableSessionId INTEGER NOT NULL UNIQUE,
            PlacedAtSimulationSecond INTEGER NOT NULL
                CHECK (PlacedAtSimulationSecond >= 0),
            TotalPriceCents INTEGER NOT NULL
                CHECK (TotalPriceCents >= 0),
            FOREIGN KEY (TableSessionId)
                REFERENCES TableSessions(TableSessionId)
                ON DELETE RESTRICT
        );
        """;

    await orderSchemaCommand.ExecuteNonQueryAsync(cancellationToken);
}

using (var orderDetailSchemaCommand = connection.CreateCommand())
{
    orderDetailSchemaCommand.CommandText = """
        CREATE TABLE IF NOT EXISTS SessionGuests (
            SessionGuestId INTEGER PRIMARY KEY AUTOINCREMENT,

            TableSessionId INTEGER NOT NULL,

            SeatNumber INTEGER NOT NULL
                CHECK (SeatNumber BETWEEN 1 AND 4),

            Gender TEXT NOT NULL
                CHECK (Gender IN ('Male', 'Female')),

            UNIQUE (TableSessionId, SeatNumber),

            FOREIGN KEY (TableSessionId)
                REFERENCES TableSessions(TableSessionId)
                ON DELETE RESTRICT
        );

        CREATE INDEX IF NOT EXISTS IX_SessionGuests_Session
        ON SessionGuests(TableSessionId);


        CREATE TABLE IF NOT EXISTS OrderItems (
            OrderItemId INTEGER PRIMARY KEY AUTOINCREMENT,

            OrderId INTEGER NOT NULL,

            SessionGuestId INTEGER NOT NULL,

            MenuItemId INTEGER NOT NULL,

            Quantity INTEGER NOT NULL
                CHECK (Quantity > 0),

            ItemNameSnapshot TEXT NOT NULL,

            UnitPriceCents INTEGER NOT NULL
                CHECK (UnitPriceCents >= 0),

            PreparationSeconds INTEGER NOT NULL
                CHECK (PreparationSeconds >= 0),

            ConsumptionSeconds INTEGER NOT NULL
                CHECK (ConsumptionSeconds >= 0),

            UNIQUE (OrderId, SessionGuestId, MenuItemId),

            FOREIGN KEY (OrderId)
                REFERENCES Orders(OrderId)
                ON DELETE RESTRICT,

            FOREIGN KEY (SessionGuestId)
                REFERENCES SessionGuests(SessionGuestId)
                ON DELETE RESTRICT,

            FOREIGN KEY (MenuItemId)
                REFERENCES MenuItems(MenuItemId)
                ON DELETE RESTRICT
        );

        CREATE INDEX IF NOT EXISTS IX_OrderItems_Order
        ON OrderItems(OrderId);

        CREATE INDEX IF NOT EXISTS IX_OrderItems_Guest
        ON OrderItems(SessionGuestId);
        """;

    await orderDetailSchemaCommand.ExecuteNonQueryAsync(
        cancellationToken
    );
}

using (var kitchenSchemaCommand = connection.CreateCommand())
{
    kitchenSchemaCommand.CommandText = """
        CREATE TABLE IF NOT EXISTS KitchenJobs (
            KitchenJobId INTEGER PRIMARY KEY AUTOINCREMENT,

            OrderId INTEGER NOT NULL UNIQUE,

            Status INTEGER NOT NULL DEFAULT 0
                CHECK (Status IN (0, 1, 2, 3)),

            PreparationSpeedMultiplier INTEGER NOT NULL DEFAULT 1
                CHECK (PreparationSpeedMultiplier IN (1, 10)),

            BasePreparationSeconds INTEGER NOT NULL
                CHECK (BasePreparationSeconds >= 0),

            TotalPreparationSeconds INTEGER NOT NULL
                CHECK (TotalPreparationSeconds >= 0),

            QueuedAtSimulationSecond INTEGER NOT NULL
                CHECK (QueuedAtSimulationSecond >= 0),

            StartedAtSimulationSecond INTEGER,

            ReadyAtSimulationSecond INTEGER,

            ServedAtSimulationSecond INTEGER,

            FOREIGN KEY (OrderId)
                REFERENCES Orders(OrderId)
                ON DELETE RESTRICT
        );

        CREATE INDEX IF NOT EXISTS IX_KitchenJobs_Queue
        ON KitchenJobs (
            Status,
            QueuedAtSimulationSecond,
            KitchenJobId
        );

        CREATE UNIQUE INDEX IF NOT EXISTS UX_KitchenJobs_Preparing
        ON KitchenJobs(Status)
        WHERE Status = 1;
        """;

    await kitchenSchemaCommand.ExecuteNonQueryAsync(cancellationToken);
}

using (var deliverySettingsCommand = connection.CreateCommand())
{
    deliverySettingsCommand.CommandText = """
        CREATE TABLE IF NOT EXISTS TableDeliverySettings (
            TableId INTEGER PRIMARY KEY,

            DeliverySeconds INTEGER NOT NULL
                CHECK (DeliverySeconds IN (4, 6, 9)),

            FOREIGN KEY (TableId)
                REFERENCES RestaurantTables(TableId)
                ON DELETE RESTRICT
        );
        """;

    await deliverySettingsCommand.ExecuteNonQueryAsync(
        cancellationToken
    );
}


using (var deliveryScheduleCommand = connection.CreateCommand())
{
    deliveryScheduleCommand.CommandText = """
        CREATE TABLE IF NOT EXISTS KitchenDeliverySchedules (
            KitchenJobId INTEGER PRIMARY KEY,

            DeliveryStartedAtSimulationSecond INTEGER NOT NULL
                CHECK (DeliveryStartedAtSimulationSecond >= 0),

            DeliveryFinishesAtSimulationSecond INTEGER NOT NULL,

            DeliverySeconds INTEGER NOT NULL
                CHECK (DeliverySeconds > 0),

            CHECK (
                DeliveryFinishesAtSimulationSecond =
                DeliveryStartedAtSimulationSecond + DeliverySeconds
            ),

            FOREIGN KEY (KitchenJobId)
                REFERENCES KitchenJobs(KitchenJobId)
                ON DELETE CASCADE
        );

        CREATE INDEX IF NOT EXISTS
            IX_KitchenDeliverySchedules_Finish
        ON KitchenDeliverySchedules(
            DeliveryFinishesAtSimulationSecond
        );
        """;

    await deliveryScheduleCommand.ExecuteNonQueryAsync(
        cancellationToken
    );
}

using (var cleaningCommand = connection.CreateCommand())
{
    cleaningCommand.CommandText = """
        CREATE TABLE IF NOT EXISTS TableCleaningCycles (
            TableSessionId INTEGER PRIMARY KEY,

            TableId INTEGER NOT NULL,

            CleaningStartedAtSimulationSecond INTEGER NOT NULL
                CHECK (CleaningStartedAtSimulationSecond >= 0),

            CleaningFinishesAtSimulationSecond INTEGER NOT NULL,

            CompletedAtSimulationSecond INTEGER NULL,

            CHECK (
                CleaningFinishesAtSimulationSecond =
                CleaningStartedAtSimulationSecond + 30
            ),

            CHECK (
                CompletedAtSimulationSecond IS NULL
                OR CompletedAtSimulationSecond =
                    CleaningFinishesAtSimulationSecond
            ),

            FOREIGN KEY (TableSessionId)
                REFERENCES TableSessions(TableSessionId)
                ON DELETE RESTRICT,

            FOREIGN KEY (TableId)
                REFERENCES RestaurantTables(TableId)
                ON DELETE RESTRICT
        );

        CREATE UNIQUE INDEX IF NOT EXISTS
            UX_TableCleaningCycles_ActiveTable
        ON TableCleaningCycles(TableId)
        WHERE CompletedAtSimulationSecond IS NULL;
        """;

    await cleaningCommand.ExecuteNonQueryAsync(
        cancellationToken
    );
}


using (var cancellationCommand = connection.CreateCommand())
{
    cancellationCommand.CommandText = """
        CREATE TABLE IF NOT EXISTS OrderCancellations (
            OrderId INTEGER PRIMARY KEY,

            KitchenJobId INTEGER NOT NULL UNIQUE,

            PreviousKitchenStatus INTEGER NOT NULL
                CHECK (PreviousKitchenStatus IN (0, 1)),

            PreparationSpeedMultiplier INTEGER NOT NULL
                CHECK (PreparationSpeedMultiplier IN (1, 10)),

            BasePreparationSeconds INTEGER NOT NULL
                CHECK (BasePreparationSeconds >= 0),

            TotalPreparationSeconds INTEGER NOT NULL
                CHECK (TotalPreparationSeconds >= 0),

            QueuedAtSimulationSecond INTEGER NOT NULL,

            StartedAtSimulationSecond INTEGER,

            CancelledAtSimulationSecond INTEGER NOT NULL
                CHECK (
                    CancelledAtSimulationSecond >=
                    QueuedAtSimulationSecond
                ),

            FOREIGN KEY (OrderId)
                REFERENCES Orders(OrderId)
                ON DELETE RESTRICT
        );
        """;

    await cancellationCommand.ExecuteNonQueryAsync(
        cancellationToken
    );
}

        // Populate the menu only when SQLite is empty.
await MenuSeeder.SeedIfEmptyAsync(connection, cancellationToken);
await MenuPreparationMigration.ApplyAsync(
    connection,
    cancellationToken
);

//
// Seed real restaurant tables only for the actual app database.
// Temporary test databases must remain free to define their own tables.
//

string actualDataSource =
    new SqliteConnectionStringBuilder(
        connection.ConnectionString
    ).DataSource;

bool isRealRestaurantDatabase =
    !string.IsNullOrWhiteSpace(actualDataSource)
    && actualDataSource != ":memory:"
    && string.Equals(
        Path.GetFullPath(actualDataSource),
        Path.GetFullPath(DatabasePath),
        StringComparison.OrdinalIgnoreCase
    );

if (isRealRestaurantDatabase)
{
    await RestaurantTableSeeder.SeedAsync(
        connection.ConnectionString,
        cancellationToken
    );
}


    }
    
}

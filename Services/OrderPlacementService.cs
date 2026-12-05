
using Microsoft.Data.Sqlite;
using RestaurantOS.Data;
using RestaurantOS.Models;

namespace RestaurantOS.Services;

public sealed record PlacedOrderResult(
    long TableSessionId,
    long OrderId,
    long KitchenJobId,
    long TotalPriceCents,
    int TotalPreparationSeconds
);

public sealed class OrderPlacementService
{
   
private readonly string _connectionString;

private readonly KitchenJobRepository _kitchenJobs;

public OrderPlacementService(string? connectionString = null)
{
    _connectionString =
        connectionString ?? DatabaseInitializer.ConnectionString;

    _kitchenJobs = new KitchenJobRepository(
        _connectionString
    );
}


    public async Task<PlacedOrderResult> PlaceOrderAsync(
        OrderPlacementRequest request,
        long simulationSecond,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.TableId <= 0 || simulationSecond < 0)
            throw new ArgumentException("Invalid table or simulation time.");

        if (request.PreparationSpeedMultiplier is not (1 or 10))
            throw new ArgumentException("Preparation speed must be 1 or 10.");

        if (request.Guests is null || request.Guests.Count is < 1 or > 4)
            throw new ArgumentException("An order requires 1 to 4 guests.");

        var seats = new HashSet<int>();

        foreach (var guest in request.Guests)
        {
            if (guest is null ||
                guest.SeatNumber is < 1 or > 4 ||
                !seats.Add(guest.SeatNumber))
            {
                throw new ArgumentException("Invalid or duplicate seat.");
            }

            if (guest.Gender is not ("Male" or "Female"))
                throw new ArgumentException("Invalid guest gender.");

            if (guest.Products is null || guest.Products.Count == 0)
                throw new ArgumentException("Each guest needs a product.");

            var productIds = new HashSet<long>();

            foreach (var product in guest.Products)
            {
                if (product is null ||
                    product.MenuItemId <= 0 ||
                    product.Quantity <= 0 ||
                    !productIds.Add(product.MenuItemId))
                {
                    throw new ArgumentException(
                        "Invalid or duplicate product.");
                }
            }
        }

        await using var connection = new SqliteConnection(
    _connectionString);

        await connection.OpenAsync(cancellationToken);

        using var transaction = connection.BeginTransaction();

        // Reserve the available table.
        await using (var tableCommand = connection.CreateCommand())
        {
            tableCommand.Transaction = transaction;
            tableCommand.CommandText = """
                UPDATE RestaurantTables
                SET Status = 1
                WHERE TableId = $tableId AND Status = 0;
                """;

            tableCommand.Parameters.AddWithValue(
                "$tableId", request.TableId);

            int changed = await tableCommand.ExecuteNonQueryAsync(
                cancellationToken);

            if (changed != 1)
                throw new InvalidOperationException(
                    "Table does not exist or is not available.");
        }

        long sessionId = await InsertAsync(
            connection, transaction,
            """
            INSERT INTO TableSessions (
                TableId, GuestCount, StartedAtSimulationSecond
            )
            VALUES ($table, $count, $time)
            RETURNING TableSessionId;
            """,
            cancellationToken,
            ("$table", request.TableId),
            ("$count", request.Guests.Count),
            ("$time", simulationSecond)
        );

        long orderId = await InsertAsync(
            connection, transaction,
            """
            INSERT INTO Orders (
                TableSessionId, PlacedAtSimulationSecond, TotalPriceCents
            )
            VALUES ($session, $time, 0)
            RETURNING OrderId;
            """,
            cancellationToken,
            ("$session", sessionId),
            ("$time", simulationSecond)
        );

        var timingItems =
            new List<(long SessionGuestId, int PreparationSeconds)>();

        long totalPriceCents = 0;

        foreach (var guest in request.Guests)
        {
            long guestId = await InsertAsync(
                connection, transaction,
                """
                INSERT INTO SessionGuests (
                    TableSessionId, SeatNumber, Gender
                )
                VALUES ($session, $seat, $gender)
                RETURNING SessionGuestId;
                """,
                cancellationToken,
                ("$session", sessionId),
                ("$seat", guest.SeatNumber),
                ("$gender", guest.Gender)
            );

            foreach (var product in guest.Products)
            {
                var menuItem = await LoadMenuItemAsync(
                    connection,
                    transaction,
                    product.MenuItemId,
                    cancellationToken);

                totalPriceCents = checked(
                    totalPriceCents +
                    checked(menuItem.PriceCents * product.Quantity));

                timingItems.Add((
                    guestId,
                    menuItem.PreparationSeconds
                ));

                await InsertAsync(
                    connection, transaction,
                    """
                    INSERT INTO OrderItems (
                        OrderId,
                        SessionGuestId,
                        MenuItemId,
                        Quantity,
                        ItemNameSnapshot,
                        UnitPriceCents,
                        PreparationSeconds,
                        ConsumptionSeconds
                    )
                    VALUES (
                        $order, $guest, $item, $quantity,
                        $name, $price, $prep, $consume
                    )
                    RETURNING OrderItemId;
                    """,
                    cancellationToken,
                    ("$order", orderId),
                    ("$guest", guestId),
                    ("$item", product.MenuItemId),
                    ("$quantity", product.Quantity),
                    ("$name", menuItem.Name),
                    ("$price", menuItem.PriceCents),
                    ("$prep", menuItem.PreparationSeconds),
                    ("$consume", menuItem.ConsumptionSeconds)
                );
            }
        }

        var timing = OrderTimingService.CalculatePreparation(
            timingItems,
            request.PreparationSpeedMultiplier
        );

        await using (var priceCommand = connection.CreateCommand())
        {
            priceCommand.Transaction = transaction;
            priceCommand.CommandText = """
                UPDATE Orders
                SET TotalPriceCents = $total
                WHERE OrderId = $order;
                """;

            priceCommand.Parameters.AddWithValue(
                "$total", totalPriceCents);
            priceCommand.Parameters.AddWithValue(
                "$order", orderId);

            await priceCommand.ExecuteNonQueryAsync(
                cancellationToken);
        }

        long kitchenJobId = await _kitchenJobs.AddQueuedJobAsync(
            connection,
            transaction,
            orderId,
            timing,
            request.PreparationSpeedMultiplier,
            simulationSecond,
            cancellationToken
        );

        transaction.Commit();

        return new PlacedOrderResult(
            sessionId,
            orderId,
            kitchenJobId,
            totalPriceCents,
            timing.TotalPreparationSeconds
        );
    }

    private static async Task<long> InsertAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;

        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);

        object? result = await command.ExecuteScalarAsync(
            cancellationToken);

        return result is long id
            ? id
            : throw new InvalidOperationException(
                "Database insert failed.");
    }

    private static async Task<(
        string Name,
        long PriceCents,
        int PreparationSeconds,
        int ConsumptionSeconds)> LoadMenuItemAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long menuItemId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;

        command.CommandText = """
            SELECT
                NameEn,
                PriceCents,
                PreparationSeconds,
                ConsumptionSeconds
            FROM MenuItems
            WHERE MenuItemId = $id AND IsActive = 1;
            """;

        command.Parameters.AddWithValue("$id", menuItemId);

        await using var reader = await command.ExecuteReaderAsync(
            cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException(
                $"Active menu item {menuItemId} was not found.");
        }

        return (
            reader.GetString(0),
            reader.GetInt64(1),
            checked((int)reader.GetInt64(2)),
            checked((int)reader.GetInt64(3))
        );
    }
}

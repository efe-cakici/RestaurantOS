
using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace RestaurantOS.Data;

public static class MenuSeeder
{
    private const string ResourceName =
        "RestaurantOS.Data.MenuSeed.json";

    public static async Task SeedIfEmptyAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken = default)
    {
        // Check existing SQLite records.
        await using var checkCommand = connection.CreateCommand();

        checkCommand.CommandText =
            "SELECT COUNT(*) FROM Categories;";

        long categoryCount = (long)(
            await checkCommand.ExecuteScalarAsync(cancellationToken)
            ?? 0L
        );

        checkCommand.CommandText =
            "SELECT COUNT(*) FROM MenuItems;";

        long itemCount = (long)(
            await checkCommand.ExecuteScalarAsync(cancellationToken)
            ?? 0L
        );

        // Preserve existing menu data and user settings.
        if (categoryCount > 0 || itemCount > 0)
        {
            if (categoryCount == 4 && itemCount == 72)
            {
                await SyncImagePathsAsync(
                    connection,
                    cancellationToken);

                return;
            }

            throw new InvalidOperationException(
                "SQLite menu contains incomplete or unexpected data. " +
                "Automatic initialization was stopped to protect it."
            );
        }

        // Read the JSON embedded in RestaurantOS.
        using var stream = typeof(MenuSeeder)
            .Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new FileNotFoundException(
                "Embedded MenuSeed.json was not found."
            );

        using var document = await JsonDocument.ParseAsync(
            stream,
            cancellationToken: cancellationToken
        );

        var categories = document.RootElement
            .GetProperty("Categories");

        var items = document.RootElement
            .GetProperty("MenuItems");

        int activeCount = 0;

        foreach (var item in items.EnumerateArray())
        {
            if (item.GetProperty("IsActive").GetBoolean())
                activeCount++;
        }

        if (categories.GetArrayLength() != 4 ||
            items.GetArrayLength() != 72 ||
            activeCount != 62)
        {
            throw new InvalidDataException(
                "Menu seed validation failed."
            );
        }

        // Insert everything as one transaction.
        using var transaction = connection.BeginTransaction();

        // Insert categories first.
        await using var categoryCommand =
            connection.CreateCommand();

        categoryCommand.Transaction = transaction;

        categoryCommand.CommandText = """
            INSERT INTO Categories
            (
                CategoryId,
                CategoryCode,
                CategoryName,
                DisplayOrder
            )
            VALUES ($id, $code, $name, $order);
            """;

        foreach (var category in categories.EnumerateArray())
        {
            categoryCommand.Parameters.Clear();

            categoryCommand.Parameters.AddWithValue(
                "$id",
                category.GetProperty("CategoryId").GetInt32());

            categoryCommand.Parameters.AddWithValue(
                "$code",
                category.GetProperty("CategoryCode").GetString()!);

            categoryCommand.Parameters.AddWithValue(
                "$name",
                category.GetProperty("CategoryName").GetString()!);

            categoryCommand.Parameters.AddWithValue(
                "$order",
                category.GetProperty("DisplayOrder").GetInt32());

            await categoryCommand.ExecuteNonQueryAsync(
                cancellationToken);
        }

        // Insert the 72 menu products.
        await using var itemCommand =
            connection.CreateCommand();

        itemCommand.Transaction = transaction;

        itemCommand.CommandText = """
            INSERT INTO MenuItems
            (
                MenuItemId,
                CategoryId,
                ItemCode,
                NameEn,
                NameTr,
                PriceCents,
                PreparationSeconds,
                ConsumptionSeconds,
                IsActive,
                DisplayOrder,
                ImagePath
            )
            VALUES
            (
                $id, $categoryId, $code, $nameEn, $nameTr,
                $priceCents, $preparation, $consumption,
                $isActive, $displayOrder, $imagePath
            );
            """;

        foreach (var item in items.EnumerateArray())
        {
            itemCommand.Parameters.Clear();

            decimal priceUsd =
                item.GetProperty("PriceUsd").GetDecimal();

            decimal cents = priceUsd * 100m;

            if (cents < 0 || cents != decimal.Truncate(cents))
            {
                throw new InvalidDataException(
                    "Invalid USD price in menu seed."
                );
            }

            object imagePath = DBNull.Value;

            if (item.TryGetProperty("ImagePath", out var image) &&
                image.ValueKind == JsonValueKind.String)
            {
                imagePath = image.GetString()!;
            }

            itemCommand.Parameters.AddWithValue(
                "$id",
                item.GetProperty("MenuItemId").GetInt32());

            itemCommand.Parameters.AddWithValue(
                "$categoryId",
                item.GetProperty("CategoryId").GetInt32());

            itemCommand.Parameters.AddWithValue(
                "$code",
                item.GetProperty("ItemCode").GetString()!);

            itemCommand.Parameters.AddWithValue(
                "$nameEn",
                item.GetProperty("NameEn").GetString()!);

            itemCommand.Parameters.AddWithValue(
                "$nameTr",
                item.GetProperty("NameTr").GetString()!);

            itemCommand.Parameters.AddWithValue(
                "$priceCents",
                decimal.ToInt64(cents));

            itemCommand.Parameters.AddWithValue(
                "$preparation",
                item.GetProperty("PreparationSeconds").GetInt32());

            itemCommand.Parameters.AddWithValue(
                "$consumption",
                item.GetProperty("ConsumptionSeconds").GetInt32());

            itemCommand.Parameters.AddWithValue(
                "$isActive",
                item.GetProperty("IsActive").GetBoolean() ? 1 : 0);

            itemCommand.Parameters.AddWithValue(
                "$displayOrder",
                item.GetProperty("DisplayOrder").GetInt32());

            itemCommand.Parameters.AddWithValue(
                "$imagePath",
                imagePath);

            await itemCommand.ExecuteNonQueryAsync(
                cancellationToken);
        }

        // Commit only after all records are inserted.
        transaction.Commit();
    }

    // Synchronize image paths without changing existing menu data.
    private static async Task SyncImagePathsAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken = default)
    {
        using var stream = typeof(MenuSeeder)
            .Assembly
            .GetManifestResourceStream(ResourceName)
            ?? throw new FileNotFoundException(
                "Embedded MenuSeed.json was not found.");

        using var document = await JsonDocument.ParseAsync(
            stream,
            cancellationToken: cancellationToken);

        var items = document.RootElement
            .GetProperty("MenuItems");

        if (items.GetArrayLength() != 72)
        {
            throw new InvalidDataException(
                "Invalid menu item count.");
        }

        using var transaction = connection.BeginTransaction();

        var existingPaths =
            new Dictionary<string, string?>();

        await using (var readCommand = connection.CreateCommand())
        {
            readCommand.Transaction = transaction;

            readCommand.CommandText = """
                SELECT ItemCode, ImagePath
                FROM MenuItems;
                """;

            await using var reader =
                await readCommand.ExecuteReaderAsync(
                    cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                existingPaths.Add(
                    reader.GetString(0),
                    reader.IsDBNull(1)
                        ? null
                        : reader.GetString(1));
            }
        }

        await using var updateCommand =
            connection.CreateCommand();

        updateCommand.Transaction = transaction;

        updateCommand.CommandText = """
            UPDATE MenuItems
            SET ImagePath = $path
            WHERE ItemCode = $code;
            """;

        var processedCodes = new HashSet<string>();

        foreach (var item in items.EnumerateArray())
        {
            string code =
                item.GetProperty("ItemCode").GetString()!;

            string? imagePath =
                item.GetProperty("ImagePath").GetString();

            if (string.IsNullOrWhiteSpace(imagePath))
            {
                throw new InvalidDataException(
                    $"Missing image path: {code}");
            }

            if (!processedCodes.Add(code))
            {
                throw new InvalidDataException(
                    $"Duplicate item code: {code}");
            }

            if (!existingPaths.TryGetValue(
                code, out var currentPath))
            {
                throw new InvalidDataException(
                    $"Menu item not found: {code}");
            }

            // Skip paths that are already synchronized.
            if (currentPath == imagePath)
                continue;

            updateCommand.Parameters.Clear();

            updateCommand.Parameters.AddWithValue(
                "$code", code);

            updateCommand.Parameters.AddWithValue(
                "$path", imagePath);

            int affectedRows = await updateCommand
                .ExecuteNonQueryAsync(cancellationToken);

            if (affectedRows != 1)
            {
                throw new InvalidOperationException(
                    $"Image path update failed: {code}");
            }
        }

        transaction.Commit();
    }
}


using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace RestaurantOS.Data;

public static class MenuPreparationMigration
{
    private static readonly int[] MainCourses =
    {
        240, 240, 360, 240, 360,
        600, 600, 600, 480, 360,
        240, 240, 480, 480, 360,
        360, 480, 300, 360, 600
    };

    private static readonly int[] Starters =
    {
        120, 180, 240, 180, 180,
        180, 180, 120, 120, 180,
        180, 180, 180, 240, 300,
        180, 300, 180, 240, 120
    };

    private static readonly int[] Desserts =
    {
        60, 60, 60, 120,
        60, 60, 180, 120,
        240, 120, 120, 60,
        180, 180, 120, 120
    };

    public static async Task ApplyAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken = default)
    {
        using var transaction = connection.BeginTransaction();

        var categories = new[]
        {
            (Code: "MC", Times: MainCourses, Divisor: 4),
            (Code: "ST", Times: Starters, Divisor: 3),
            (Code: "DS", Times: Desserts, Divisor: 2)
        };

        foreach (var category in categories)
        {
            for (int i = 0; i < category.Times.Length; i++)
            {
                string itemCode =
                    $"{category.Code}-{i + 1:D3}";

                int oldSeconds = category.Times[i];

                int newSeconds =
                    (oldSeconds + category.Divisor - 1)
                    / category.Divisor;

                using var check = connection.CreateCommand();

                check.Transaction = transaction;

                check.CommandText = """
                    SELECT PreparationSeconds
                    FROM MenuItems
                    WHERE ItemCode = $code;
                    """;

                check.Parameters.AddWithValue(
                    "$code", itemCode);

                object? result =
                    await check.ExecuteScalarAsync(
                        cancellationToken);

                if (result is null || result is DBNull)
                {
                    throw new InvalidOperationException(
                        $"Menu item not found: {itemCode}");
                }

                long currentSeconds = Convert.ToInt64(result);

                // Already updated: do not divide again.
                if (currentSeconds == newSeconds)
                    continue;

                // Protect unexpected existing values.
                if (currentSeconds != oldSeconds)
                {
                    throw new InvalidOperationException(
                        $"Unexpected preparation time: {itemCode}");
                }

                using var update = connection.CreateCommand();

                update.Transaction = transaction;

                update.CommandText = """
                    UPDATE MenuItems
                    SET PreparationSeconds = $newSeconds
                    WHERE ItemCode = $code
                      AND PreparationSeconds = $oldSeconds;
                    """;

                update.Parameters.AddWithValue(
                    "$newSeconds", newSeconds);

                update.Parameters.AddWithValue(
                    "$oldSeconds", oldSeconds);

                update.Parameters.AddWithValue(
                    "$code", itemCode);

                int affected =
                    await update.ExecuteNonQueryAsync(
                        cancellationToken);

                if (affected != 1)
                {
                    throw new InvalidOperationException(
                        $"Menu update failed: {itemCode}");
                }
            }
        }

        transaction.Commit();
    }
}

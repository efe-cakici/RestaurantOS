
using RestaurantOS.Data;
using RestaurantOS.Models;
using Microsoft.Data.Sqlite;

namespace RestaurantOS.Services;

public sealed class MenuService
{
    // Retrieves active menu products from local SQLite.
    public async Task<List<MenuCatalogItem>> GetActiveMenuAsync(
        CancellationToken cancellationToken = default)
    {
        const string query = """
            SELECT
                m.MenuItemId,
                m.ItemCode,
                m.NameEn,
                m.PriceCents,
                m.PreparationSeconds,
                m.ImagePath,
                c.CategoryId,
                c.CategoryCode,
                c.CategoryName,
                c.DisplayOrder AS CategoryDisplayOrder,
                m.DisplayOrder AS ItemDisplayOrder
            FROM MenuItems AS m
            INNER JOIN Categories AS c
                ON m.CategoryId = c.CategoryId
            WHERE m.IsActive = 1
            ORDER BY
                c.DisplayOrder,
                m.DisplayOrder,
                m.MenuItemId;
            """;

        var products = new List<MenuCatalogItem>();

        await using var connection =
            new SqliteConnection(
                DatabaseInitializer.ConnectionString
            );

        await connection.OpenAsync(cancellationToken);

        await using var command =
            connection.CreateCommand();

        command.CommandText = query;

        await using var reader =
            await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            var product = new MenuCatalogItem
            {
                MenuItemId = checked((int)reader.GetInt64(0)),

                ItemCode = reader.GetString(1),

                NameEn = reader.GetString(2),

                // Convert SQLite cents to USD.
                PriceUsd = reader.GetInt64(3) / 100m,

                PreparationSeconds =
                    checked((int)reader.GetInt64(4)),

                ImagePath = reader.IsDBNull(5)
                    ? null
                    : reader.GetString(5),

                CategoryId = checked((int)reader.GetInt64(6)),

                CategoryCode = reader.GetString(7),

                CategoryName = reader.GetString(8),

                CategoryDisplayOrder =
                    checked((byte)reader.GetInt64(9)),

                ItemDisplayOrder =
                    checked((short)reader.GetInt64(10))
            };

            products.Add(product);
        }

        return products;
    }
}

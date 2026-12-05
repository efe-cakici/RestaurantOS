using Microsoft.Data.Sqlite;
using RestaurantOS.Data;
using RestaurantOS.Models;

namespace RestaurantOS.Services;

public sealed class MenuManagementService
{
    private readonly string _connectionString;
    public MenuManagementService(string? connectionString = null) =>
        _connectionString = connectionString ?? DatabaseInitializer.ConnectionString;

    public async Task<IReadOnlyList<MenuManagementItem>> LoadAsync(CancellationToken ct = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(ct);
        var items = await ReadAsync(connection, null, ct);
        ValidateCatalog(items);
        return items.AsReadOnly();
    }

    public async Task SaveAsync(IReadOnlyDictionary<long, bool> original,
        IReadOnlyDictionary<long, bool> draft, CancellationToken ct = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(ct);
        using var transaction = connection.BeginTransaction();
        var items = await ReadAsync(connection, transaction, ct);
        ValidateCatalog(items);
        if (original.Count != items.Count || draft.Count != items.Count ||
            items.Any(x => !original.TryGetValue(x.MenuItemId, out bool old) ||
                old != x.IsActive || !draft.ContainsKey(x.MenuItemId)))
            throw new InvalidOperationException("The saved menu has changed. Reload the menu before saving.");

        foreach (var category in MenuManagementCategory.All)
        {
            int active = items.Count(x => x.CategoryCode == category.Code && draft[x.MenuItemId]);
            if (active < category.Minimum)
                throw new InvalidOperationException($"{category.Name} requires at least {category.Minimum} active items.");
        }

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE MenuItems SET IsActive = $active WHERE MenuItemId = $id;";
        var activeParameter = command.Parameters.Add("$active", SqliteType.Integer);
        var idParameter = command.Parameters.Add("$id", SqliteType.Integer);
        foreach (var item in items.Where(x => x.IsActive != draft[x.MenuItemId]))
        {
            activeParameter.Value = draft[item.MenuItemId] ? 1 : 0;
            idParameter.Value = item.MenuItemId;
            if (await command.ExecuteNonQueryAsync(ct) != 1)
                throw new InvalidOperationException("A menu item could not be updated.");
        }
        transaction.Commit();
    }

    private static async Task<List<MenuManagementItem>> ReadAsync(SqliteConnection connection,
        SqliteTransaction? transaction, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT m.MenuItemId, c.CategoryCode, m.ItemCode, m.NameEn,
                   m.PriceCents, m.ImagePath, m.IsActive, m.DisplayOrder
            FROM MenuItems m JOIN Categories c ON c.CategoryId = m.CategoryId
            ORDER BY c.DisplayOrder, m.DisplayOrder, m.MenuItemId;
            """;
        var items = new List<MenuManagementItem>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            items.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetInt64(4), reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetInt64(6) == 1, checked((int)reader.GetInt64(7))));
        return items;
    }

    private static void ValidateCatalog(IReadOnlyList<MenuManagementItem> items)
    {
        if (items.Count != 72 || MenuManagementCategory.All.Any(c =>
            items.Count(i => i.CategoryCode == c.Code) != c.Total))
            throw new InvalidOperationException("The menu catalog does not match the expected four categories and 72 products.");
    }
}

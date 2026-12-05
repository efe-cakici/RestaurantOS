using System;
using System.IO;
using System.Text.Json;
using RestaurantOS.Models;

namespace RestaurantOS.Services;

public sealed class SettingsService
{
    public const int MinimumNameLength = 3;
    public const int MaximumNameLength = 15;
    public static string SettingsPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RestaurantOS", "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public ApplicationSettings LoadOrCreate()
    {
        if (!File.Exists(SettingsPath))
        {
            var defaults = new ApplicationSettings();
            Save(defaults);
            return defaults;
        }
        var value = JsonSerializer.Deserialize<ApplicationSettings>(File.ReadAllText(SettingsPath), JsonOptions)
            ?? throw new InvalidDataException("Settings file is empty.");
        return Normalize(value);
    }

    public static ApplicationSettings Normalize(ApplicationSettings value)
    {
        ArgumentNullException.ThrowIfNull(value);
        string name = (value.RestaurantName ?? string.Empty).Trim();
        if (name.Length < MinimumNameLength || name.Length > MaximumNameLength || name.Any(char.IsControl))
            throw new ArgumentException($"Restaurant name must contain {MinimumNameLength}–{MaximumNameLength} characters without control characters.");
        return value with { RestaurantName = name };
    }

    public void Save(ApplicationSettings value)
    {
        value = Normalize(value);
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        string temp = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, JsonOptions);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, SettingsPath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

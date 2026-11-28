using System.Text.Json;
using System.Text.Json.Nodes;

namespace PrivateType.Core.Settings;

// Unreadable means the settings are safe defaults rather than what the file holds.
public sealed record SettingsLoadResult(PortableSettings Settings, string? Warning = null, bool Unreadable = false);

public sealed class PortableSettingsStore(string dataDirectory)
{
    private const string SettingsFileName = "settings.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string SettingsPath => Path.Combine(dataDirectory, SettingsFileName);

    public SettingsLoadResult Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return new SettingsLoadResult(PortableSettings.Default);

            var root = JsonNode.Parse(File.ReadAllText(SettingsPath));
            var migrated = root is null ? null : PortableSettingsMigration.MigrateToCurrent(root);
            var shortcutUnreadable = migrated is not null && DropUnreadableHistoryShortcut(migrated);
            var settings = migrated?.Deserialize<PortableSettings>(JsonOptions);
            if (settings is null)
                return new SettingsLoadResult(PortableSettings.Default, "Saved settings were ignored: Settings file is empty.", Unreadable: true);

            var (repaired, repairedNames) = PortableSettingsValidator.Repair(settings);
            IReadOnlyList<string> resetNames = shortcutUnreadable ? ["recent dictations shortcut", .. repairedNames] : repairedNames;
            return resetNames.Count == 0
                ? new SettingsLoadResult(settings)
                : new SettingsLoadResult(repaired, $"Some saved settings were invalid and have been reset: {string.Join(", ", resetNames)}.");
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            return new SettingsLoadResult(PortableSettings.Default, "Saved settings could not be read; safe defaults were restored.", Unreadable: true);
        }
    }

    // Every copy shares one file, and the settings being saved may come from elsewhere (an import) or
    // from an older version. Settings this version does not write are kept from the file on disk, and
    // a newer schema version is never lowered, or that version would migrate its own file again.
    private JsonObject MergeWithSavedFile(PortableSettings settings)
    {
        var saved = ReadSavedFile();
        var savedSchema = saved?[nameof(PortableSettings.SchemaVersion)] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;
        var schemaVersion = Math.Max(Math.Max(settings.SchemaVersion, savedSchema), PortableSettingsMigration.CurrentSchemaVersion);
        var merged = JsonSerializer.SerializeToNode(settings with { SchemaVersion = schemaVersion }, JsonOptions)!.AsObject();
        foreach (var (name, savedValue) in saved ?? [])
        {
            if (!merged.ContainsKey(name))
                merged[name] = savedValue?.DeepClone();
        }
        return merged;
    }

    private JsonObject? ReadSavedFile()
    {
        try
        {
            return File.Exists(SettingsPath) ? JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // A hand-edited shortcut of the wrong shape would otherwise fail the whole file and reset every setting.
    private static bool DropUnreadableHistoryShortcut(JsonNode root)
    {
        if (root is not JsonObject settings || settings[nameof(PortableSettings.HistoryShortcut)] is not { } shortcut)
            return false;
        try
        {
            shortcut.Deserialize<KeyChord>(JsonOptions);
            return false;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            settings.Remove(nameof(PortableSettings.HistoryShortcut));
            return true;
        }
    }

    public void Save(PortableSettings settings)
    {
        var validationError = PortableSettingsValidator.Validate(settings);
        if (validationError is not null)
            throw new ArgumentException(validationError, nameof(settings));

        Directory.CreateDirectory(dataDirectory);
        var temporaryPath = $"{SettingsPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryPath, MergeWithSavedFile(settings).ToJsonString(JsonOptions));
            File.Move(temporaryPath, SettingsPath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }
}

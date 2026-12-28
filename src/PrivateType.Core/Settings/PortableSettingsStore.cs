using System.Text.Json;
using System.Text.Json.Nodes;

namespace PrivateType.Core.Settings;

// Unreadable means the settings are safe defaults rather than what the file holds.
public sealed record SettingsLoadResult(PortableSettings Settings, string? Warning = null, bool Unreadable = false);

public sealed class PortableSettingsStore(string dataDirectory)
{
    private const string SettingsFileName = "settings.json";
    // A virus scanner or a sync tool can hold the file for a moment; giving up at once would reset every setting.
    private const int ReadAttempts = 20;
    private static readonly TimeSpan ReadRetryDelay = TimeSpan.FromMilliseconds(50);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    // The last load reset some or all of what the file holds, so the next save would lose it for good.
    private bool fileWasReset;

    public string SettingsPath => Path.Combine(dataDirectory, SettingsFileName);

    public SettingsLoadResult Load()
    {
        var loaded = LoadFile();
        fileWasReset = loaded.Warning is not null;
        return loaded;
    }

    private SettingsLoadResult LoadFile()
    {
        try
        {
            return File.Exists(SettingsPath) ? FromJson(JsonNode.Parse(ReadFileOnceFree())) : new SettingsLoadResult(PortableSettings.Default);
        }
        // ArgumentException: the file names one setting twice.
        catch (Exception exception) when (exception is JsonException or IOException or ArgumentException)
        {
            return new SettingsLoadResult(PortableSettings.Default, "Saved settings could not be read; safe defaults were restored.", Unreadable: true);
        }
    }

    // For loading only: saving runs on the window thread, so it never waits; SettingsInUse tries it again.
    private string ReadFileOnceFree()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(SettingsPath);
            }
            catch (IOException) when (attempt < ReadAttempts && File.Exists(SettingsPath))
            {
                Thread.Sleep(ReadRetryDelay);
            }
        }
    }

    private static readonly SettingsLoadResult EmptyFile =
        new(PortableSettings.Default, "Saved settings were ignored: Settings file is empty.", Unreadable: true);

    private static SettingsLoadResult FromJson(JsonNode? root)
    {
        if (root is null)
            return EmptyFile;

        var migrated = PortableSettingsMigration.MigrateToCurrent(root);
        var shortcutUnreadable = DropUnreadableHistoryShortcut(migrated);
        var settings = migrated.Deserialize<PortableSettings>(JsonOptions);
        return settings is null ? EmptyFile : Repaired(settings, shortcutUnreadable);
    }

    private static SettingsLoadResult Repaired(PortableSettings settings, bool shortcutUnreadable)
    {
        var (repaired, repairedNames) = PortableSettingsValidator.Repair(settings);
        IReadOnlyList<string> resetNames = shortcutUnreadable ? ["recent dictations shortcut", .. repairedNames] : repairedNames;
        return resetNames.Count == 0
            ? new SettingsLoadResult(settings)
            : new SettingsLoadResult(repaired, $"Some saved settings were invalid and have been reset: {string.Join(", ", resetNames)}.");
    }

    // Every copy shares one file, and the settings being saved may come from elsewhere (an import) or
    // from an older version. Settings this version does not write are kept from the file on disk, and
    // a newer schema version is never lowered, or that version would migrate its own file again.
    private JsonObject MergeWithSavedFile(PortableSettings settings)
    {
        var saved = ReadSavedFile();
        var schemaVersion = Math.Max(Math.Max(settings.SchemaVersion, SchemaVersionOf(saved)), PortableSettingsMigration.CurrentSchemaVersion);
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
            var saved = File.Exists(SettingsPath) ? JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject : null;
            // Reading the count finds a setting named twice here rather than while merging.
            return saved?.Count > 0 ? saved : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static int SchemaVersionOf(JsonObject? saved) =>
        saved?[nameof(PortableSettings.SchemaVersion)] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;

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
            KeepFileThatWasReset();
            File.Move(temporaryPath, SettingsPath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    // Vocabulary built up over months is in there; the copy lets it be put back by hand.
    private void KeepFileThatWasReset()
    {
        // Kept once: the save itself may still fail and be tried again.
        if (fileWasReset && File.Exists(SettingsPath))
            File.Copy(SettingsPath, Path.Combine(dataDirectory, $"settings.before-reset-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json"), overwrite: true);
        fileWasReset = false;
    }
}

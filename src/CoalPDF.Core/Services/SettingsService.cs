using System.Text.Json;

namespace CoalPDF.Core;

public sealed record SessionEntry(string Path, int Page);
public sealed record ReaderSettings
{
    public ColorFilterSettings Filters { get; init; } = new();
    public List<ThemePreset> Presets { get; init; } = [];
    public List<SessionEntry> Session { get; init; } = [];
    public List<string> Recent { get; init; } = [];
    public Dictionary<string, int[]> Bookmarks { get; init; } = new();
    public string? ActivePath { get; init; }
    public bool Continuous { get; init; }
    public string? AppTheme { get; init; }
    public string? LightAppTheme { get; init; }
    public string? DarkAppTheme { get; init; }
    public bool SyncPdfWithAppTheme { get; init; }
    public bool AutoCheckForUpdates { get; init; } = true;
    public bool AutoDownloadUpdates { get; init; } = true;
    public DateTimeOffset? LastUpdateCheckUtc { get; init; }
}

public sealed class SettingsService(string directory, string? legacyDirectory = null)
{
    public SettingsService() : this(Path.Combine(SettingsRoot, "CoalPDF"), Path.Combine(SettingsRoot, "NightPDF")) { }

    private static string SettingsRoot =>
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify);

    private string SettingsPath => Path.Combine(directory, "settings.json");

    public ReaderSettings Load()
    {
        try
        {
            return JsonStore.Read<ReaderSettings>(SettingsPath) ??
                (legacyDirectory is null ? null : JsonStore.Read<ReaderSettings>(Path.Combine(legacyDirectory, "settings.json"))) ??
                new();
        }
        catch (JsonException) { return new(); }
        catch (IOException) { return new(); }
        catch (UnauthorizedAccessException) { return new(); }
    }

    public void Save(ReaderSettings settings) => JsonStore.Write(SettingsPath, settings);
}

internal static class JsonStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static T? Read<T>(string path)
    {
        try
        {
            using var input = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(input, Options);
        }
        catch (FileNotFoundException) { return default; }
        catch (DirectoryNotFoundException) { return default; }
    }

    public static void Write<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".coalpdf-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = File.Create(temporary))
                JsonSerializer.Serialize(output, value, Options);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}

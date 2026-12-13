using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CoalPDF.Core;

namespace CoalPDF.Desktop.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly SettingsService settings = new();
    private readonly ReaderSettings saved;
    private readonly List<DocumentTabViewModel> closed = [];
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ?
        StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    [ObservableProperty] private DocumentTabViewModel? active;
    public ColorFilterViewModel ColorFilters { get; }
    public ColorFilterSettings Filters { get => ColorFilters.Filters; set => ColorFilters.Filters = value; }
    [ObservableProperty] private bool continuous;

    public ObservableCollection<DocumentTabViewModel> Documents { get; } = [];
    public ObservableCollection<ThemePreset> Presets { get; }
    public ObservableCollection<string> Recent { get; }
    public Dictionary<string, int[]> Bookmarks { get; }
    public string? AppTheme { get; set; }
    public string? LightAppTheme { get; set; }
    public string? DarkAppTheme { get; set; }
    public bool SyncPdfWithAppTheme { get; set; }
    public bool AutoCheckForUpdates { get; set; }
    public bool AutoDownloadUpdates { get; set; }
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }

    public MainWindowViewModel()
    {
        saved = settings.Load();
        ColorFilters = new(saved.Filters);
        continuous = saved.Continuous;
        AppTheme = saved.AppTheme;
        LightAppTheme = saved.LightAppTheme;
        DarkAppTheme = saved.DarkAppTheme;
        SyncPdfWithAppTheme = saved.SyncPdfWithAppTheme;
        AutoCheckForUpdates = saved.AutoCheckForUpdates;
        AutoDownloadUpdates = saved.AutoDownloadUpdates;
        LastUpdateCheckUtc = saved.LastUpdateCheckUtc;
        Presets = new(ThemePresetService.BuiltIn.Concat(saved.Presets));
        Recent = new(saved.Recent);
        Bookmarks = new(saved.Bookmarks, PathComparer);
    }

    public async Task RestoreAsync()
    {
        foreach (var entry in saved.Session)
        {
            if (!File.Exists(entry.Path)) continue;
            try { await OpenAsync(entry.Path, entry.Page); }
            catch (Exception e) when (e is not OutOfMemoryException) { RestoreError = e.Message; }
        }

        Active = Documents.FirstOrDefault(doc => PathComparer.Equals(doc.Path, saved.ActivePath)) ?? Active;
    }

    public string? RestoreError { get; private set; }

    public async Task OpenAsync(string path, int? initialPage = null, string? password = null)
    {
        path = Path.GetFullPath(path);
        var existing = Documents.FirstOrDefault(doc => PathComparer.Equals(doc.Path, path));
        if (existing is not null)
        {
            Active = existing;
            if (initialPage is int number) existing.Page = Math.Clamp(number, 1, existing.Count);
            return;
        }

        var document = await Task.Run(() =>
        {
            var text = new PdfSearchService(path, password);
            var metadata = text.Inspect();
            if (metadata.Count == 0) throw new InvalidDataException("This PDF has no pages.");
            return new DocumentTabViewModel(path, metadata, text, AnnotationPersistenceService.Load(path))
            {
                Password = password,
                Page = Math.Clamp(initialPage ?? 1, 1, metadata.Count)
            };
        });
        Documents.Add(document);
        Active = document;

        var oldPath = Recent.FirstOrDefault(recent => PathComparer.Equals(recent, path));
        if (oldPath is not null) Recent.Remove(oldPath);
        Recent.Insert(0, path);
        if (Recent.Count > 12) Recent.RemoveAt(12);
    }

    public void Close(DocumentTabViewModel document)
    {
        var index = Documents.IndexOf(document);
        if (index < 0) return;
        var wasActive = document == Active;
        closed.RemoveAll(tab => PathComparer.Equals(tab.Path, document.Path));
        closed.Add(document);
        if (closed.Count > 12) closed.RemoveAt(0);
        Documents.RemoveAt(index);
        if (wasActive)
            Active = Documents.Count == 0 ? null : Documents[Math.Min(index, Documents.Count - 1)];
    }

    public bool ReopenClosed()
    {
        while (closed.Count > 0)
        {
            var document = closed[^1];
            closed.RemoveAt(closed.Count - 1);
            if (Documents.Any(open => PathComparer.Equals(open.Path, document.Path))) continue;
            if (!File.Exists(document.Path)) continue;
            Documents.Add(document);
            Active = document;
            return true;
        }
        return false;
    }

    public void NextTab()
    {
        if (Documents.Count > 1)
            Active = Documents[(Documents.IndexOf(Active!) + 1) % Documents.Count];
    }

    public void SavePreset(string name)
    {
        var existing = Presets.Skip(ThemePresetService.BuiltIn.Count)
            .FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) Presets.Remove(existing);
        Presets.Add(new(name, Filters));
    }

    public void Save() => settings.Save(new ReaderSettings
    {
        Filters = Filters,
        Presets = Presets.Skip(ThemePresetService.BuiltIn.Count).ToList(),
        Recent = Recent.ToList(),
        Bookmarks = Bookmarks,
        Session = Documents.Select(doc => new SessionEntry(doc.Path, doc.PersistedPage)).ToList(),
        ActivePath = Active?.Path,
        Continuous = Continuous,
        AppTheme = AppTheme,
        LightAppTheme = LightAppTheme,
        DarkAppTheme = DarkAppTheme,
        AutoCheckForUpdates = AutoCheckForUpdates,
        AutoDownloadUpdates = AutoDownloadUpdates,
        LastUpdateCheckUtc = LastUpdateCheckUtc,
        SyncPdfWithAppTheme = SyncPdfWithAppTheme
    });
}

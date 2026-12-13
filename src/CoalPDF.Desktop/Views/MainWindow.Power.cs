using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CoalPDF.Core;
using CoalPDF.Desktop.Assets;
using CoalPDF.Desktop.Controls;
using CoalPDF.Desktop.ViewModels;
using CoalPDF.Desktop.Views.Overlays;
using UglyToad.PdfPig.Exceptions;

namespace CoalPDF.Desktop.Views;

public sealed partial class MainWindow
{
    private readonly Dictionary<DocumentTabViewModel, ReadingSession> sessions = [];
    private readonly Dictionary<DocumentTabViewModel, Stack<AnnotationItem[]>> undo = [];
    private readonly Dictionary<DocumentTabViewModel, Stack<AnnotationItem[]>> redo = [];
    private bool synchronizingScroll;
    private bool coverOffset = true;
    private bool updatingTints;
    private double rulerPosition = .5;
    private bool rulerFollow = true;
    private double autoSpeed = 1;
    private DateTimeOffset? focusEnd;
    private readonly DispatcherTimer studyClock = new() { Interval = TimeSpan.FromSeconds(1) };
    private const string CoverLabel = "Cover page starts alone";

    private ToggleButton TrimButton => Part<ToggleButton>(Ribbon, "TrimButton");
    private ToggleButton RulerButton => Part<ToggleButton>(Ribbon, "RulerButton");
    private ComboBox StampChoice => Part<ComboBox>(Ribbon, "StampChoice");
    private ToggleButton BookToggle => Part<ToggleButton>(StatusBar, "BookToggle");
    private ToggleButton CoverToggle => Part<ToggleButton>(StatusBar, "CoverToggle");
    private Slider GuideHeight => Part<Slider>(FilterDrawer, "RulerHeight");
    private Slider GuideOpacity => Part<Slider>(FilterDrawer, "RulerOpacity");
    private ToggleButton SyncSplit => Part<ToggleButton>(WorkspaceView, "SyncSplit");
    private ToggleButton AutoScrollButton => Part<ToggleButton>(StatusBar, "AutoScrollButton");
    private Button AutoSpeedButton => Part<Button>(StatusBar, "AutoSpeedButton");
    private TextBlock AutoSpeedLabel => Part<TextBlock>(StatusBar, nameof(AutoSpeedLabel));
    private TextBlock TimerLabel => Part<TextBlock>(StatusBar, nameof(TimerLabel));
    private Button TimerButton => Part<Button>(StatusBar, "TimerButton");
    private TextBox BackgroundTint => Part<TextBox>(FilterDrawer, "BackgroundTint");
    private TextBox ForegroundTint => Part<TextBox>(FilterDrawer, "ForegroundTint");
    private ToggleButton ImagePreserve => Part<ToggleButton>(FilterDrawer, "ImagePreserve");

    private void WirePowerFeatures()
    {
        Part<Button>(Chrome, "PaletteButton").Click += async (_, _) => await ShowCommands();
        Part<Button>(FilterDrawer, "MetadataButton").Click += async (_, _) => await ShowMetadata();
        Part<Button>(FilterDrawer, "StudyExport").Click += async (_, _) => await ExportStudyNotes();
        Part<Button>(FilterDrawer, "StudyDeck").Click += async (_, _) => await ExportStudyDeck();
        TrimButton.Click += (_, _) => UpdateReadingTools();
        RulerButton.Click += (_, _) => { rulerFollow = true; UpdateReadingTools(); };
        CoverToggle.Click += (_, _) => SetCover(CoverToggle.IsChecked == true);
        foreach (var slider in new[] { GuideHeight, GuideOpacity })
            slider.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) UpdateReadingTools(); };
        StampChoice.SelectionChanged += (_, _) => UpdateReadingTools();
        ImagePreserve.Click += (_, _) =>
            SetFilters(workspace.Filters with { ImagePreservation = ImagePreserve.IsChecked == true ? 1 : 0 });
        BackgroundTint.TextChanged += (_, _) => PreviewTints(true);
        ForegroundTint.TextChanged += (_, _) => PreviewTints(false);
        AutoScrollButton.Click += (_, _) => EnableAutoScroll(AutoScrollButton.IsChecked == true);
        AutoSpeedButton.Click += (_, _) => ShowSpeed();
        TimerButton.Click += (_, _) => ShowFocusTimer();
        BookToggle.Click += (_, _) => SetBookLayout(BookToggle.IsChecked == true);

        foreach (var pane in new[] { PrimaryPane, SecondaryPane })
        {
            pane.SelectionCompleted += ShowSelectionTools;
            pane.ScrollProgressChanged += SynchronizeScroll;
            pane.ScrollProgressChanged += (_, _) => DismissSelectionToolbar();
        }

        PrimaryPane.AutoScrollEnded += () => AutoScrollButton.IsChecked = false;
        AddHandler(KeyUpEvent, (_, e) =>
        {
            if (e.Key == Key.Space) PrimaryPane.SpaceDown = SecondaryPane.SpaceDown = false;
            if (e.Key is Key.LeftAlt or Key.RightAlt) SetLoupe(false);
        }, RoutingStrategies.Tunnel);
        Deactivated += (_, _) =>
        {
            PrimaryPane.SpaceDown = SecondaryPane.SpaceDown = false;
            SetLoupe(false);
        };
        workspace.Documents.CollectionChanged += (_, e) =>
        {
            if (e.Action != System.Collections.Specialized.NotifyCollectionChangedAction.Remove || e.OldItems is null) return;
            foreach (var document in e.OldItems.OfType<DocumentTabViewModel>())
            {
                sessions.Remove(document);
                undo.Remove(document);
                redo.Remove(document);
                organizerDrafts.Remove(document);
            }
        };
        studyClock.Tick += (_, _) => TickReadingSession();
        Opened += (_, _) => studyClock.Start();
        Closed += (_, _) => studyClock.Stop();
    }

    private void PreviewTints(bool background)
    {
        if (updatingTints || synchronizing) return;
        var value = background ? BackgroundTint.Text : ForegroundTint.Text;
        if (!ColorFilterMath.IsHexColor(value)) return;
        var settings = workspace.Filters;
        SetFilters(background ? settings with { BackgroundTint = value, TintPaper = !settings.Dark } :
            settings with { ForegroundTint = value, TintPaper = !settings.Dark });
    }

    private void SyncThemeEditor()
    {
        updatingTints = true;
        var current = workspace.Filters;
        ImagePreserve.IsChecked = current.ImagePreservation > 0;
        UpdateTintSwatch("BackgroundTintPreview", current.BackgroundTint, "#F2EFE9");
        UpdateTintSwatch("ForegroundTintPreview", current.ForegroundTint, "#1E1E1E");
        if (BackgroundTint.Text != current.BackgroundTint) BackgroundTint.Text = current.BackgroundTint;
        if (ForegroundTint.Text != current.ForegroundTint) ForegroundTint.Text = current.ForegroundTint;
        updatingTints = false;
    }

    private void WireTintSwatch(TextBox input)
    {
        var button = Part<Button>(FilterDrawer, input.Name + "Swatch");
        var palette = new WrapPanel { Width = 130, ItemSpacing = 4, LineSpacing = 4 };
        var flyout = new Flyout { Content = palette };
        foreach (var color in new[] { "#F2EFE9", "#FFFFFF", "#E7EFF7", "#FFF0D6", "#CFDBEA", "#1E1E1E", "#000000", "#20252D", "#372A21", "#DCE3EC" })
        {
            var swatch = new Button
            {
                Classes = { "icon-button" },
                Content = new Border
                {
                    Width = 17, Height = 17, CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Color.Parse(color))
                }
            };
            Avalonia.Automation.AutomationProperties.SetName(swatch, color);
            ToolTip.SetTip(swatch, color);
            swatch.Click += (_, _) => { input.Text = color; flyout.Hide(); };
            palette.Children.Add(swatch);
        }
        button.Flyout = flyout;
    }

    private void UpdateTintSwatch(string name, string? color, string fallback)
    {
        var swatch = Part<Border>(FilterDrawer, name);
        swatch.Background = new SolidColorBrush(Color.Parse(ColorFilterMath.IsHexColor(color) ? color! : fallback));
        ToolTip.SetTip(swatch, color ?? fallback);
    }

    private void SetDark(bool enabled)
    {
        var settings = workspace.Filters;
        if (enabled && settings.TintPaper)
            settings = settings with { TintPaper = false, BackgroundTint = "#12161C", ForegroundTint = "#DCE3EC" };
        SetFilters(settings with { Dark = enabled });
    }

    private void ApplyThemeByName(string name)
    {
        var theme = workspace.Presets.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (theme is null) SetStatus($"Theme not found: {name}");
        else SetFilters(theme.Filters);
    }

    private async Task<bool> HandlePowerShortcut(KeyEventArgs e)
    {
        if (e.Key is Key.LeftAlt or Key.RightAlt) SetLoupe(true);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            if (e.Key == Key.S) { e.Handled = true; EnableAutoScroll(AutoScrollButton.IsChecked != true); return true; }
            if (e.Key == Key.R)
            {
                e.Handled = true;
                RulerButton.IsChecked = RulerButton.IsChecked != true;
                UpdateReadingTools();
                return true;
            }
        }

        if (e.Source is TextBox && e.Key is not Key.K and not Key.P) return false;
        if (e.Key == Key.Space && e.Source is not Button and not ComboBox)
        {
            PrimaryPane.SpaceDown = SecondaryPane.SpaceDown = true;
            e.Handled = true;
            return true;
        }
        if (e.Key is Key.Up or Key.Down && (AutoScrollButton.IsChecked == true || RulerButton.IsChecked == true))
        {
            var direction = e.Key == Key.Up ? 1 : -1;
            if (AutoScrollButton.IsChecked == true) SetSpeed(autoSpeed + direction * .2);
            else
            {
                rulerFollow = false;
                rulerPosition = Math.Clamp(rulerPosition - direction * .03, .04, .96);
                UpdateReadingTools();
            }
            e.Handled = true;
            return true;
        }
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return false;
        if (e.Key == Key.K || e.Key == Key.P && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            await ShowCommands();
            return true;
        }
        if (e.Key is Key.Z or Key.Y)
        {
            e.Handled = true;
            ApplyHistory(e.Key == Key.Y || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            return true;
        }
        return false;
    }

    private void SetLoupe(bool enabled)
    {
        PrimaryPane.SetLoupe(enabled);
        SecondaryPane.SetLoupe(enabled);
    }

    private void UpdateReadingTools()
    {
        double? ruler = RulerButton.IsChecked == true ? rulerPosition : null;
        var stamp = (StampChoice.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "IMPORTANT";
        Part<StackPanel>(FilterDrawer, "RulerSettings").IsVisible = ruler.HasValue;
        PrimaryPane.SetReadingTools(TrimButton.IsChecked == true, ruler, stamp, GuideHeight.Value, GuideOpacity.Value, rulerFollow);
        SecondaryPane.SetReadingTools(TrimButton.IsChecked == true, ruler, stamp, GuideHeight.Value, GuideOpacity.Value, rulerFollow);
    }

    private void EnableAutoScroll(bool enabled)
    {
        enabled &= workspace.Active is not null;
        AutoScrollButton.IsChecked = enabled;
        if (enabled)
        {
            if (BookToggle.IsChecked == true) SetBookLayout(false);
            ContinuousButton.IsChecked = true;
            SetContinuous(true);
        }
        PrimaryPane.SetAutoScroll(enabled);
    }

    private void SetSpeed(double speed)
    {
        autoSpeed = Math.Clamp(speed, .2, 5);
        PrimaryPane.AutoScrollSpeed = autoSpeed;
        AutoSpeedLabel.Text = $"{autoSpeed:0.0}×";
    }

    private void ShowSpeed()
    {
        var speed = new Slider { Minimum = .2, Maximum = 5, Value = autoSpeed, Width = 172 };
        speed.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) SetSpeed(speed.Value); };
        new Flyout { Content = new StackPanel { Spacing = 6, Children = { new TextBlock { Text = "Auto-scroll speed" }, speed } } }
            .ShowAt(AutoSpeedButton);
    }

    private void SetBookLayout(bool enabled)
    {
        BookToggle.IsChecked = enabled;
        if (enabled)
        {
            EnableAutoScroll(false);
            SplitToggle.IsChecked = ContinuousButton.IsChecked = false;
            SetContinuous(false);
        }
        RefreshSplit(reset: true);
    }

    private void SetCover(bool enabled)
    {
        coverOffset = enabled;
        CoverToggle.IsChecked = enabled;
        RefreshSplit(true);
    }

    private int PageStep => BookToggle.IsChecked == true ? 2 : 1;

    private void SynchronizeScroll(ReaderPane pane, double progress)
    {
        if (synchronizingScroll || SyncSplit.IsChecked != true || SplitToggle.IsChecked != true) return;
        synchronizingScroll = true;
        try { (pane == PrimaryPane ? SecondaryPane : PrimaryPane).SetScrollProgress(progress); }
        finally { synchronizingScroll = false; }
    }

    private async Task ShowCommands()
    {
        var commands = new List<PaletteCommand>();
        void Add(string name, Action action) => commands.Add(new(name, () => { action(); return Task.CompletedTask; }));
        commands.AddRange([
            new("Check for updates", ShowUpdates), new("Open PDF", PickFiles), new("Export flattened PDF", Export), new("Export study notes to Markdown", ExportStudyNotes),
            new("Export Study Deck", ExportStudyDeck), new("Document metadata and fonts", ShowMetadata), new("Copy page text", CopyPageText),
            new("Extract page", () => OrganizePage(true)), new("Delete page from copy", () => OrganizePage(false)),
            new("Merge PDF", MergePdf), new("Save organized copy", SaveOrganizedCopy)
        ]);
        Add("Presentation mode", TogglePresentation);
        foreach (var theme in AppChromeTheme.All) Add("App theme · " + theme.Name, () => ApplyAppTheme(theme));
        Add("Toggle Smart Dark", () => SetDark(!workspace.Filters.Dark));
        Add("Trim white margins", () => { TrimButton.IsChecked = TrimButton.IsChecked != true; UpdateReadingTools(); });
        Add("Toggle reading ruler", () => { RulerButton.IsChecked = RulerButton.IsChecked != true; UpdateReadingTools(); });
        Add("Toggle auto-scroll", () => EnableAutoScroll(AutoScrollButton.IsChecked != true));
        Add("Book spread", () => SetBookLayout(BookToggle.IsChecked != true));
        Add("Single page", () => { SetBookLayout(false); SplitToggle.IsChecked = false; ContinuousButton.IsChecked = false; SetContinuous(false); RefreshSplit(true); });
        Add("Continuous scrolling", () => { SetBookLayout(false); ContinuousButton.IsChecked = true; SetContinuous(true); });
        Add("Split document view", () => { SetBookLayout(false); SplitToggle.IsChecked = SplitToggle.IsChecked != true; RefreshSplit(true); });
        Add("Search document", () => { if (distractionFree) ToggleFullScreen(); ShowDrawer(2); SearchBox.Focus(); });
        Add("Toggle inspector", () => { FiltersButton.IsChecked = FiltersButton.IsChecked != true; AnimateDock(FilterDrawer, FiltersButton.IsChecked == true, inspectorWidth); });
        Add("Rotate page clockwise", () => RotateOrganizer(90));
        Add("Rotate page counter-clockwise", () => RotateOrganizer(-90));
        Add("Duplicate selected pages", DuplicateOrganizerPages);
        Add("Toggle grayscale", () => SetFilters(workspace.Filters with { Grayscale = workspace.Filters.Grayscale > 0 ? 0 : 1 }));
        Add("Toggle warmth", () => SetFilters(workspace.Filters with { Warmth = workspace.Filters.Warmth > 0 ? 0 : .72f }));
        Add("Toggle image preservation", () => SetFilters(workspace.Filters with { ImagePreservation = workspace.Filters.ImagePreservation > 0 ? 0 : 1 }));
        Add(CoverLabel, () => SetCover(!coverOffset));
        Add("Fit page", () => SetFit("Page"));
        Add("Fit width", () => SetFit("Width"));
        Add("Toggle fullscreen", ToggleFullScreen);
        Add("Undo annotation", () => ApplyHistory(false));
        Add("Redo annotation", () => ApplyHistory(true));
        foreach (var preset in workspace.Presets) Add("Theme · " + preset.Name, () => SetFilters(preset.Filters));
        var palette = new CommandPalette(commands, input =>
            input.StartsWith(':') && int.TryParse(input.AsSpan(1), out var page) && page > 0 && workspace.Active is not null
                ? new($"Go to page {page}", () => { JumpPrimary(page); return Task.CompletedTask; }) : null);
        var selected = await palette.ShowDialog<PaletteCommand?>(this);
        if (selected is not null) await selected.Execute();
    }

    private async Task<bool> OpenWithPassword(string path, int? page)
    {
        string? password = null;
        while (true)
        {
            try
            {
                await workspace.OpenAsync(path, page, password);
                return true;
            }
            catch (PdfDocumentEncryptedException)
            {
                var input = new TextBox { PasswordChar = '●', PlaceholderText = "PDF password" };
                var dialog = new Window
                {
                    Title = "Unlock PDF",
                    Width = 405,
                    SizeToContent = SizeToContent.Height,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    CanResize = false
                };
                var unlock = new Button { Content = "Unlock", IsDefault = true };
                var cancel = new Button { Content = "Cancel", IsCancel = true };
                unlock.Click += (_, _) => dialog.Close(input.Text ?? "");
                cancel.Click += (_, _) => dialog.Close();
                dialog.Content = new StackPanel { Margin = new Thickness(16), Spacing = 8, Children =
                {
                    new TextBlock { Text = password is null ? $"Enter the password for {Path.GetFileName(path)}" : "Incorrect password. Try again." },
                    input, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { unlock, cancel } }
                }};
                dialog.Opened += (_, _) => input.Focus();
                password = await dialog.ShowDialog<string?>(this);
                if (password is null)
                {
                    SetStatus("PDF remains locked");
                    return false;
                }
            }
        }
    }

    private async Task ShowMetadata()
    {
        if (workspace.Active is not { } document) return;
        var meta = document.Metadata;
        var details = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        var header = $"Title: {meta.Title ?? document.Title}\nAuthor: {meta.Author ?? "—"}\nSubject: {meta.Subject ?? "—"}\n" +
                     $"Producer: {meta.Producer ?? "—"}\nPDF {meta.Version:0.0} · {meta.Count} pages · {meta.FileSize:N0} bytes\n" +
                     $"Encrypted: {(meta.Encrypted ? "Yes" : "No")}\n\nFonts in the text layer\n";
        details.Text = header + "Scanning…";
        var window = new Window { Title = "Document metadata and fonts", Width = 490, Height = 460,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = details };
        using var cancellation = new CancellationTokenSource();
        window.Opened += async (_, _) =>
        {
            try { details.Text = header + await Task.Run(() => document.Text.InspectFonts(cancellation.Token)); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { details.Text = header + ex.Message; }
        };
        await window.ShowDialog(this);
        cancellation.Cancel();
    }

    private async Task ExportStudyNotes()
    {
        if (workspace.Active is not { } document) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export study notes", DefaultExtension = "md",
            SuggestedFileName = Path.GetFileNameWithoutExtension(document.Path) + "-study.md",
            FileTypeChoices = [new FilePickerFileType("Markdown") { Patterns = ["*.md"] }]
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        var notes = document.Annotations.ToArray();
        var bookmarks = BookmarksFor(document);
        try
        {
            var markdown = await Task.Run(() => StudyNotesExporter.Create(document.Title, notes, bookmarks, document.GetWords));
            await File.WriteAllTextAsync(path, markdown);
            SetStatus("Study notes exported");
        }
        catch (Exception ex) { SetStatus(ex.Message); }
    }

    private void ShowSelectionTools(PdfPageCanvas canvas)
    {
        if (canvas.Document is not { } document) return;
        var words = canvas.SelectedText;
        var bounds = canvas.SelectedBounds.ToArray();
        if (words.Length == 0 || bounds.Length == 0) return;
        var page = canvas.Page;
        var anchor = new PagePoint(bounds[0].X, bounds[0].Y);
        DismissSelectionToolbar();
        var toolbar = new SelectionToolbar();
        selectionToolbar = toolbar;
        var overlay = View<Canvas>("ReadingOverlays");
        overlay.Children.Add(toolbar);
        void Invoke(Func<Task> action, Action<Func<Task>> add)
        {
            add(async () =>
            {
                DismissSelectionToolbar();
                if (canvas.Document != document || canvas.Page != page) return;
                canvas.ClearTextSelection();
                try { await action(); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { SetStatus(ex.Message); }
            });
        }

        Task Mark(AnnotationKind kind, string color)
        {
            ChangeAnnotations(document, list => list.Add(new(page, kind)
                { Rectangles = bounds, Text = words, Style = new(color) }));
            return Task.CompletedTask;
        }

        foreach (var (name, color) in new[] { ("Yellow", "#FFE179"), ("Mint", "#79E7C3"), ("Pink", "#F899C7"), ("Blue", "#8ABEFF") })
            Invoke(() => Mark(AnnotationKind.Highlight, color), action => toolbar.AddSwatch(name, color, action));
        toolbar.AddDivider();
        void Add(string label, string icon, Func<Task> action) =>
            Invoke(action, run => toolbar.AddAction(label, icon, run));
        Add("Underline", "M1,8 H13 V10 H1 Z M2,2 H4 V5 H10 V2 H12 V7 H2 Z", () => Mark(AnnotationKind.Underline, "#79E7C3"));
        Add("Strike", "M1,6 H13 V8 H1 Z M3,2 H11 V4 H3 Z M3,10 H11 V12 H3 Z", () => Mark(AnnotationKind.Strikethrough, "#F899C7"));
        Add("Note", "F0 M1,1 H13 V9 L9,13 H1 Z M2,2 V12 H8 V8 H12 V2 Z", async () =>
        {
            var answer = await Prompt("Note on selection", "Add your note", words, true);
            if (string.IsNullOrWhiteSpace(answer?.Text)) return;
            ChangeAnnotations(document, items => items.Add(new(page, AnnotationKind.Note) { Points = [anchor], Text = answer.Text }));
        });
        toolbar.AddDivider();
        Add("Copy", "F0 M1,1 H10 V10 H1 Z M2,2 H9 V9 H2 Z M4,11 H11 V4 H13 V13 H4 Z", async () =>
        {
            if (Clipboard is { } clipboard) await clipboard.SetTextAsync(words);
        });
        Add("Cite", "M1,2 H6 V7 L3,11 H1 L3,7 H1 Z M8,2 H13 V7 L10,11 H8 L10,7 H8 Z", async () =>
        {
            if (Clipboard is { } clipboard) await clipboard.SetTextAsync($"“{words}” — {document.Title}, p. {page}");
        });
        Add("Define", "F0 M1,1 H13 V13 H1 Z M2,2 H6.5 V12 H2 Z M7.5,2 H12 V12 H7.5 Z", async () =>
        {
            var term = words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).First();
            await Launcher.LaunchUriAsync(new Uri("https://www.merriam-webster.com/dictionary/" + Uri.EscapeDataString(term)));
        });

        toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = toolbar.DesiredSize;
        var origin = canvas.TranslatePoint(canvas.FromPagePoint(anchor), overlay);
        if (origin is null) { DismissSelectionToolbar(); return; }
        var area = new Rect(overlay.Bounds.Size);
        if (focusedPane.TranslatePoint(default, overlay) is { } paneOrigin && focusedPane.Bounds.Width > size.Width + 12)
            area = new Rect(paneOrigin, focusedPane.Bounds.Size).Intersect(area);
        const double margin = 6;
        var above = origin.Value.Y - size.Height - 8;
        Canvas.SetLeft(toolbar, Math.Clamp(origin.Value.X - size.Width / 2, area.X + margin,
            Math.Max(area.X + margin, area.Right - size.Width - margin)));
        Canvas.SetTop(toolbar, Math.Clamp(above < area.Y + margin ? origin.Value.Y + 20 : above,
            area.Y + margin, Math.Max(area.Y + margin, area.Bottom - size.Height - margin)));
    }

    private void ApplyHistory(bool forward)
    {
        if (focusedPane.Document is not { } document) return;
        var from = forward ? redo : undo;
        var to = forward ? undo : redo;
        if (!from.TryGetValue(document, out var source) || !source.TryPeek(out var snapshot)) return;
        var current = document.Annotations.ToArray();
        if (!WriteAnnotations(document, snapshot.ToList())) return;
        source.Pop();
        History(to, document).Push(current);
    }

    private static Stack<AnnotationItem[]> History(Dictionary<DocumentTabViewModel, Stack<AnnotationItem[]>> map,
        DocumentTabViewModel document)
    {
        if (!map.TryGetValue(document, out var history)) map[document] = history = new();
        return history;
    }

    private void TickReadingSession()
    {
        var now = DateTimeOffset.UtcNow;
        if (workspace.Active is { } document && IsActive)
        {
            if (!sessions.TryGetValue(document, out var state)) sessions[document] = state = new();
            state.Seconds++;
            state.Pages.Add(PrimaryPane.Page);
            if (BookToggle.IsChecked == true && SecondaryArea.IsVisible) state.Pages.Add(SecondaryPane.Page);
            var perPage = state.Seconds / (double)Math.Max(1, state.Pages.Count);
            var remaining = TimeSpan.FromSeconds(perPage * Math.Max(0, document.Count - PrimaryPane.Page));
            ToolTip.SetTip(TimerButton, $"{state.Pages.Count} pages viewed · {TimeSpan.FromSeconds(state.Seconds):m\\:ss} reading\n" +
                $"Estimated time remaining: {remaining:hh\\:mm\\:ss}");
        }
        if (focusEnd is not { } end) return;
        if (now >= end)
        {
            focusEnd = null;
            TimerLabel.Text = "Focus";
            SetStatus("Focus session complete");
        }
        else TimerLabel.Text = (end - now).ToString(@"mm\:ss");
    }

    private void ShowFocusTimer()
    {
        var info = workspace.Active is { } doc && sessions.TryGetValue(doc, out var reading)
            ? $"{reading.Pages.Count} pages viewed · {TimeSpan.FromSeconds(reading.Seconds):m\\:ss} reading"
            : "No reading recorded yet";
        var toggle = new Button { Content = focusEnd is null ? "Start 25-minute focus" : "Stop focus timer" };
        var flyout = new Flyout { Content = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = info }, toggle } } };
        toggle.Click += (_, _) =>
        {
            focusEnd = focusEnd is null ? DateTimeOffset.UtcNow.AddMinutes(25) : null;
            TimerLabel.Text = focusEnd.HasValue ? "25:00" : "Focus";
            flyout.Hide();
        };
        flyout.ShowAt(TimerButton);
    }

    private sealed class ReadingSession
    {
        public HashSet<int> Pages { get; } = [];
        public int Seconds { get; set; }
    }
}

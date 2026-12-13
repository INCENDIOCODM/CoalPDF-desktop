using Avalonia.Data;
using CoalPDF.Desktop.Assets;
using CoalPDF.Desktop.Controls;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.VisualTree;
using CoalPDF.Core;
using CoalPDF.Desktop.ViewModels;

namespace CoalPDF.Desktop.Views;

public sealed partial class MainWindow : Window
{
    private static readonly FilePickerFileType PdfType = new("PDF files") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] };
    private readonly MainWindowViewModel workspace = new();
    private readonly PdfRenderService renderer = new();
    private readonly SemaphoreSlim opening = new(1);
    private readonly string[] arguments;
    private ReaderPane focusedPane;
    private SearchMatch? selectedMatch;
    private CancellationTokenSource? searchRequest;
    private bool synchronizing;
    private bool exporting;
    private WindowState previousState;
    private bool distractionFree;

    public MainWindow() : this([]) { }

    public MainWindow(string[] args)
    {
        arguments = args;
        AvaloniaXamlLoader.Load(this);
        focusedPane = PrimaryPane;
        ConfigureLists();
        WireToolbar();
        WireStudio();
        WirePowerFeatures();
        WireNavigation();
        WireChrome();
        WirePane(PrimaryPane);
        WirePane(SecondaryPane);
        SyncFilters();
        ContinuousButton.IsChecked = workspace.Continuous;
        workspace.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.Active)) RefreshDocument();
        };
        Opened += OnOpened;
        Opened += (_, _) => ToolbarIcons.Apply(Chrome, Ribbon, StatusBar);
        Closing += (_, _) => SaveSettings();
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnReadingPointerPressed, RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        if (!OperatingSystem.IsMacOS())
        {
            WindowDecorations = WindowDecorations.None;
            CaptionButtons.IsVisible = true;
            MinimizeWindow.Click += (_, _) => WindowState = WindowState.Minimized;
            MaximizeWindow.Click += (_, _) => ToggleMaximized();
            CloseWindow.Click += (_, _) => Close();
            PropertyChanged += (_, e) =>
            {
                if (e.Property == ActualTransparencyLevelProperty) UpdateBackdrop();
                if (e.Property == WindowStateProperty)
                    Part<PathIcon>(Chrome, "MaximizeIcon").Data = Geometry.Parse(WindowState == WindowState.Maximized
                        ? "F0 M3,0 H12 V9 H9 V8 H11 V1 H4 V3 H3 Z M0,3 H9 V12 H0 Z M1,4 H8 V11 H1 Z"
                        : "F0 M0,0 H12 V12 H0 Z M1,1 H11 V11 H1 Z");
            };
            if (!OperatingSystem.IsWindows()) TransparencyLevelHint = [WindowTransparencyLevel.None];
            UpdateBackdrop();
            WireTitleDragging();
        }
        else
        {
            ExtendClientAreaToDecorationsHint = false;
            TransparencyLevelHint = [WindowTransparencyLevel.None];
        }

        RefreshDocument();
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        await opening.WaitAsync();
        try
        {
            await workspace.RestoreAsync();
            if (workspace.RestoreError is { } error) SetStatus($"Session restore: {error}");
        }
        finally { opening.Release(); }

        var (files, theme, errorMessage) = ParseArguments(arguments);
        if (theme is not null) ApplyThemeByName(theme);
        if (errorMessage is not null) SetStatus(errorMessage);
        foreach (var file in files) await OpenPath(file.Path, file.Page);
        Dispatcher.UIThread.Post(() =>
        {
            if (workspace.Active is null) OpenButton.Focus();
            else PrimaryPane.Focus();
        }, DispatcherPriority.Loaded);
    }

    private static (List<(string Path, int? Page)> Files, string? Theme, string? Error) ParseArguments(string[] args)
    {
        var files = new List<(string Path, int? Page)>();
        int? page = null;
        string? theme = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--theme")
            {
                if (++i >= args.Length) return (files, theme, "Expected a theme name after --theme.");
                theme = args[i];
            }
            else if (args[i] is "-p" or "--page")
            {
                if (++i >= args.Length || !int.TryParse(args[i], out var number) || number < 1)
                    return (files, theme, "Usage: CoalPDF [-p page] [--theme name] document.pdf");
                page = number;
            }
            else
            {
                files.Add((args[i], page));
                page = null;
            }
        }
        return (files, theme, page is null ? null : "Usage: CoalPDF [-p page] document.pdf");
    }

    private void ConfigureLists()
    {
        Tabs.ItemsSource = workspace.Documents;
        ConfigureTabDragging();
        Tabs.ItemTemplate = new FuncDataTemplate<DocumentTabViewModel>((doc, _) =>
        {
            if (doc is null) return new TextBlock();
            var title = new TextBlock { Text = doc.Title, MaxWidth = 150, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis };
            var close = new Button { Content = "×", Width = 18, MinHeight = 22, Padding = new Thickness(0),
                Classes = { "compact", "quiet" } };
            ToolTip.SetTip(close, "Close tab");
            Avalonia.Automation.AutomationProperties.SetName(close, $"Close {doc.Title}");
            close.Click += (_, _) => CloseDocument(doc);
            var details = new TextBlock { FontSize = 12, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center };
            details.Bind(TextBlock.TextProperty, new MultiBinding
            {
                StringFormat = "Page {0} of {1}",
                Bindings = { new Binding(nameof(doc.Page)) { Source = doc }, new Binding(nameof(doc.Count)) { Source = doc } }
            });
            var badge = new Border
            {
                Classes = { "pdf-badge" }, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = "PDF", Classes = { "pdf-badge-label" } }
            };
            var caption = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6,
                Children = { badge, title, details } };
            ToolTip.SetTip(caption, doc.Path);
            var open = new Button { Content = "+", Classes = { "icon-button", "new-document-tab" } };
            ToolTip.SetTip(open, "New tab (Ctrl+O)");
            Avalonia.Automation.AutomationProperties.SetName(open, "New tab");
            open.Click += async (_, _) => await PickFiles();
            var chip = new Border
            {
                Classes = { "tab-chip" },
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { caption, close } }
            };
            var tab = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { chip, open } };
            WireTabDrag(caption, doc);
            tab.AddHandler(PointerPressedEvent, (_, e) =>
            {
                if (e.GetCurrentPoint(tab).Properties.PointerUpdateKind != PointerUpdateKind.MiddleButtonPressed) return;
                CloseDocument(doc);
                e.Handled = true;
            }, RoutingStrategies.Tunnel);
            return tab;
        });
        Tabs.SelectionChanged += (_, _) =>
        {
            if (!synchronizing && Tabs.SelectedItem is DocumentTabViewModel document) workspace.Active = document;
        };

        Thumbnails.ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel());
        Thumbnails.ItemTemplate = new FuncDataTemplate<int>((_, _) =>
        {
            var thumb = new PdfPageCanvas { Thumbnail = true, HorizontalAlignment = HorizontalAlignment.Center };
            var label = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, Classes = { "muted" } };
            var card = new Border { Classes = { "thumbnail-card" }, Child = thumb, HorizontalAlignment = HorizontalAlignment.Center };
            var badge = new Border { Classes = { "thumbnail-label" }, Child = label, HorizontalAlignment = HorizontalAlignment.Center };
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch, Spacing = 3, Children = { card, badge } };
            void Setup()
            {
                if (stack.DataContext is not int page || workspace.Active is not { } document) return;
                thumb.Load(document, page);
                ConfigureDrawerThumbnail(thumb);
                label.Text = $"Page {page}";
            }
            stack.DataContextChanged += (_, _) => Setup();
            thumb.PageSized += Setup;
            return stack;
        }, supportsRecycling: true);

        ConfigureOutline();
        SearchResults.ItemTemplate = new FuncDataTemplate<SearchMatch>((match, _) =>
            new TextBlock { Text = match?.Display, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        SplitDocument.ItemsSource = workspace.Documents;
        SplitDocument.ItemTemplate = new FuncDataTemplate<DocumentTabViewModel>((document, _) =>
            new TextBlock { Text = document?.Title, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis });
        PresetBox.ItemsSource = workspace.Presets;
        PresetBox.ItemTemplate = new FuncDataTemplate<ThemePreset>((preset, _) => new TextBlock { Text = preset?.Name });
    }

    private void WireToolbar()
    {
        OpenButton.Click += async (_, _) => await PickFiles();
        EmptyOpen.Click += async (_, _) => await PickFiles();
        RecentButton.Click += (_, _) => ShowRecent();
        MoreButton.Click += (_, _) => ShowMore();
        PreviousButton.Click += (_, _) => JumpPrimary(AdjacentPage(-1));
        NextButton.Click += (_, _) => JumpPrimary(AdjacentPage(1));
        PageBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            if (int.TryParse(PageBox.Text, out var page)) JumpPrimary(page);
            UpdatePageDisplay();
            e.Handled = true;
        };

        ZoomOut.Click += (_, _) => focusedPane.SmoothZoomOut();
        ZoomIn.Click += (_, _) => focusedPane.SmoothZoomIn();
        ZoomLabel.Click += (_, _) => focusedPane.SmoothZoomReset();
        FitWidth.Click += (_, _) => SetFit("Width");
        FitPage.Click += (_, _) => SetFit("Page");
        SingleLayout.Click += (_, _) =>
        {
            ContinuousButton.IsChecked = SplitToggle.IsChecked = BookToggle.IsChecked = false;
            EnableAutoScroll(false);
            SetContinuous(false);
            RefreshSplit(reset: true);
        };

        ContinuousButton.Click += (_, _) =>
        {
            if (ContinuousButton.IsChecked == true && BookToggle.IsChecked == true) SetBookLayout(false);
            if (ContinuousButton.IsChecked != true) EnableAutoScroll(false);
            SetContinuous(ContinuousButton.IsChecked == true);
            UpdateLayoutSelection();
        };
        SplitToggle.Click += (_, _) =>
        {
            BookToggle.IsChecked = false;
            RefreshSplit(reset: true);
        };
        SplitDocument.SelectionChanged += (_, _) => { if (!synchronizing) RefreshSplit(reset: true); };
        SplitPrevious.Click += (_, _) => SecondaryPane.GoTo(SecondaryPane.Page - 1);
        SplitNext.Click += (_, _) => SecondaryPane.GoTo(SecondaryPane.Page + 1);
        DarkButton.Click += (_, _) => SetDark(DarkButton.IsChecked == true);
        FiltersButton.Click += (_, _) => AnimateDock(FilterDrawer, FiltersButton.IsChecked == true, inspectorWidth);

        PresetBox.SelectionChanged += (_, _) =>
        {
            if (!synchronizing && PresetBox.SelectedItem is ThemePreset preset) SetFilters(preset.Filters);
        };
        foreach (var slider in new[] { Brightness, Contrast, Warmth, Strength, Hue, Grayscale })
            slider.PropertyChanged += (_, e) =>
            {
                if (!synchronizing && e.Property == RangeBase.ValueProperty)
                    SetFilters(workspace.Filters with
                    {
                        Brightness = (float)Brightness.Value, Contrast = (float)Contrast.Value,
                        Warmth = (float)Warmth.Value, InvertStrength = (float)Strength.Value,
                        Hue = (float)Hue.Value, Grayscale = (float)Grayscale.Value
                    });
            };
        SavePreset.Click += async (_, _) =>
        {
            var response = await Prompt("Save reading preset", "Preset name", "", false);
            if (!string.IsNullOrWhiteSpace(response?.Text))
            {
                workspace.SavePreset(response.Text.Trim());
                SyncFilters();
                if (SaveSettings()) SetStatus("Reading preset saved.");
            }
        };
    }

    private void WireNavigation()
    {
        WireNavigationRail();
        Thumbnails.SelectionChanged += (_, _) =>
        {
            if (!synchronizing && Thumbnails.SelectedItem is int page) JumpPrimary(page);
        };
        SearchBox.TextChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(SearchBox.Text)) ShowDrawer(2);
            QueueSearch();
        };
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || SearchResults.ItemCount == 0) return;
            SearchResults.SelectedIndex = (SearchResults.SelectedIndex + 1) % SearchResults.ItemCount;
            SearchResults.ScrollIntoView(SearchResults.SelectedIndex);
            e.Handled = true;
        };
        SearchResults.SelectionChanged += (_, _) =>
        {
            selectedMatch = SearchResults.SelectedItem as SearchMatch;
            if (selectedMatch is { } item) JumpPrimary(item.Page, keepMatch: true);
            else ApplyAppearance();
        };
    }

    private void WirePane(ReaderPane pane)
    {
        pane.PageChanged += changed =>
        {
            if (changed == PrimaryPane && workspace.Active is { } document)
            {
                document.Page = changed.Page;
                if (BookToggle.IsChecked == true) RefreshSplit(reset: true);
                UpdatePageDisplay();
            }
            else
            {
                UpdateSplitToggles();
            }
        };
        pane.LinkActivated += (reader, link) => Jump(reader, link.Page, link.Anchor);
        pane.Interacted += changed =>
        {
            focusedPane = changed;
            changed.Focus();
            UpdatePageDisplay();
            UpdateInkProperties(ActiveTool);
        };
        pane.ZoomChanged += _ => SyncZoomControls();
        pane.AnnotationCreated += (canvas, annotation) =>
        {
            if (canvas.Document is { } document) ChangeAnnotations(document, items => items.Add(annotation));
        };
        pane.AnnotationErased += (canvas, id) =>
        {
            if (canvas.Document is { } document) ChangeAnnotations(document, items => items.RemoveAll(a => a.Id == id));
        };
        pane.NoteRequested += async (canvas, position, note) =>
        {
            if (canvas.Document is not { } document) return;
            var page = canvas.Page;
            var kind = note?.Kind ?? (canvas.Tool == ReaderTool.TextBox ? AnnotationKind.TextBox : AnnotationKind.Note);
            var response = await Prompt(kind == AnnotationKind.TextBox ? "Text box" : "Sticky note",
                "Enter text…", note?.Text ?? "", true, note is not null);
            if (response is null) return;
            ChangeAnnotations(document, items =>
            {
                if (note is not null) items.RemoveAll(item => item.Id == note.Id);
                if (!response.Delete && !string.IsNullOrWhiteSpace(response.Text))
                    items.Add((note ?? new AnnotationItem(page, kind) { Points = [position], Style = ink.Style }) with
                    { Text = response.Text.Trim() });
            });
        };
        pane.RenderFailed += message => SetStatus($"Could not render page: {message}");
    }

    private void ChangeAnnotations(DocumentTabViewModel document, Action<List<AnnotationItem>> change)
    {
        var before = document.Annotations.ToArray();
        var edited = before.ToList();
        change(edited);
        if (!WriteAnnotations(document, edited)) return;
        if (before.SequenceEqual(edited)) return;
        History(undo, document).Push(before);
        History(redo, document).Clear();
    }

    private bool WriteAnnotations(DocumentTabViewModel document, List<AnnotationItem> edited)
    {
        try
        {
            if (!document.HasPageEdits) AnnotationPersistenceService.Save(document.Path, edited);
            document.Annotations.Clear();
            document.Annotations.AddRange(edited);
            PrimaryPane.InvalidateAnnotations(document);
            SecondaryPane.InvalidateAnnotations(document);
            RefreshAuxiliaryLists();
            SetStatus(document.HasPageEdits ? "Annotations updated in organized preview" : "All changes saved");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SetStatus(e.Message);
            return false;
        }
    }

    private void RefreshDocument()
    {
        var document = workspace.Active;
        synchronizing = true;
        Tabs.SelectedItem = document;
        UpdateTabOpenButton();
        Thumbnails.ItemsSource = document?.Pages.ToArray() ?? [];
        Outline.ItemsSource = null;
        DismissSelectionToolbar();
        synchronizing = false;
        selectedMatch = null;
        focusedPane = PrimaryPane;
        EmptyState.IsVisible = document is null;
        ReadingGrid.IsVisible = document is not null;
        PrimaryPane.SetDocument(document, document?.Page ?? 1, !presenting && workspace.Continuous);
        if (document is null) EnableAutoScroll(false);
        RefreshSplit(reset: true);
        RefreshNavigation();
        RefreshAuxiliaryLists();
        RefreshOrganizer();
        ApplyAppearance();
        UpdatePageDisplay();
        QueueSearch();
    }

    private void RefreshSplit(bool reset)
    {
        UpdateLayoutSelection();
        var active = workspace.Active;
        var book = BookToggle.IsChecked == true;
        CoverToggle.IsVisible = book;
        var next = PrimaryPane.Page + 1;
        var visible = !presenting && active is not null && (book ? (!coverOffset || PrimaryPane.Page > 1) && next <= active.Count :
            SplitToggle.IsChecked == true);
        SplitDocument.IsVisible = SyncSplit.IsVisible = SplitNext.IsVisible = SplitPrevious.IsVisible = !book;
        SplitPageCount.IsVisible = !book;
        SecondaryArea.RowDefinitions[0].Height = new GridLength(book ? 0 : 42);
        SecondaryArea.IsVisible = visible;
        ReadingGrid.ColumnDefinitions[1].Width = new GridLength(visible ? 1 : 0);
        ReadingGrid.ColumnDefinitions[2].Width = visible ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (!visible)
        {
            SecondaryPane.SetDocument(null, 1, false);
            focusedPane = PrimaryPane;
            UpdatePageDisplay();
            return;
        }

        var document = book ? active! : SplitDocument.SelectedItem as DocumentTabViewModel ?? active!;
        synchronizing = true;
        SplitDocument.SelectedItem = document;
        synchronizing = false;
        var page = document == active ? Math.Min(document.Count, active!.Page + 1) : document.Page;
        SecondaryPane.SetDocument(document, reset ? page : SecondaryPane.Page, !book && workspace.Continuous);
        UpdateSplitToggles();
    }

    private void UpdateSplitToggles()
    {
        SplitPrevious.IsEnabled = SecondaryPane.Page > 1;
        SplitNext.IsEnabled = SecondaryPane.Page < (SecondaryPane.Document?.Count ?? 0);
        SplitPageCount.Text = $"{SecondaryPane.Page} / {SecondaryPane.Document?.Count ?? 0}";
    }

    private void UpdatePageDisplay()
    {
        var count = workspace.Active?.Count ?? 0;
        PageBox.Text = PrimaryPane.Page.ToString();
        PageCount.Content = $"/ {count}";
        PageCount.IsEnabled = count > 0;
        SyncZoomControls();
        UpdateOutlineHighlight();
        ToggleBookmark.Content = workspace.Active is { } bookmarkDoc &&
            BookmarksFor(bookmarkDoc).Contains(PrimaryPane.Page)
            ? "Remove bookmark" : "Bookmark page";
        PreviousButton.IsEnabled = count > 0 && PrimaryPane.Page > 1;
        NextButton.IsEnabled = PrimaryPane.Page < count;
        PageBox.IsEnabled = count > 0;
        synchronizing = true;
        Thumbnails.SelectedItem = count == 0 ? null : PrimaryPane.Page;
        synchronizing = false;
        if (Thumbnails.IsVisible && Thumbnails.ItemCount > 0)
            Thumbnails.ScrollIntoView(Math.Clamp(PrimaryPane.Page - 1, 0, Thumbnails.ItemCount - 1));
    }

    private void JumpPrimary(int page, bool keepMatch = false, PagePoint? anchor = null)
    {
        if (!keepMatch)
        {
            selectedMatch = null;
            SearchResults.SelectedIndex = -1;
        }
        ApplyAppearance();
        Jump(PrimaryPane, page, anchor);
    }

    private async void QueueSearch()
    {
        searchRequest?.Cancel();
        searchRequest = null;
        SearchResults.ItemsSource = null;
        selectedMatch = null;
        ApplyAppearance();
        if (workspace.Active is not { } document || string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            SearchStatus.Text = "";
            return;
        }

        var query = SearchBox.Text;
        var request = new CancellationTokenSource();
        searchRequest = request;
        SearchStatus.Text = "Searching…";
        try
        {
            await Task.Delay(250, request.Token);
            var matches = await Task.Run(() => document.Search(query, request.Token), request.Token);
            if (!request.IsCancellationRequested)
            {
                SearchResults.ItemsSource = matches;
                SearchStatus.Text = matches.Count == 1 ? "1 match" : $"{matches.Count} matches";
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (!request.IsCancellationRequested) SearchStatus.Text = e.Message;
        }
        finally
        {
            if (ReferenceEquals(searchRequest, request)) searchRequest = null;
            request.Dispose();
        }
    }

    private ReaderTool ActiveTool =>
        InkMode.IsChecked == true ? ink.Tool : HandTool.IsChecked == true ? ReaderTool.Hand : ReaderTool.Select;

    private void ApplyAppearance()
    {
        var tool = ActiveTool;
        PrimaryPane.SetAppearance(workspace.Filters, tool, selectedMatch, ink.Style);
        SecondaryPane.SetAppearance(workspace.Filters, tool, null, ink.Style);
        foreach (var thumbnail in Thumbnails.GetVisualDescendants().OfType<PdfPageCanvas>())
            ConfigureDrawerThumbnail(thumbnail);
        foreach (var thumbnail in OrganizerPages.GetVisualDescendants().OfType<PdfPageCanvas>())
            thumbnail.Configure(120, 155, 1, "Page", workspace.Filters);
        UpdateInkProperties(tool);
    }

    private void ConfigureDrawerThumbnail(PdfPageCanvas thumbnail) =>
        thumbnail.Configure(130, 175, 1, "Page", workspace.Filters);

    private void SetFilters(ColorFilterSettings filters)
    {
        workspace.Filters = filters;
        SyncFilters();
        ApplyAppearance();
    }

    private void SyncFilters()
    {
        var filters = workspace.Filters;
        synchronizing = true;
        DarkButton.IsChecked = filters.Dark;
        SyncThemeEditor();
        Brightness.Value = filters.Brightness;
        Contrast.Value = filters.Contrast;
        Warmth.Value = filters.Warmth;
        Strength.Value = filters.InvertStrength;
        Hue.Value = filters.Hue;
        Grayscale.Value = filters.Grayscale;
        PresetBox.SelectedItem = workspace.Presets.FirstOrDefault(preset => preset.Filters == filters);
        ReaderStatus.Text = filters.Dark ? "Smart dark: ON" : "Smart dark: OFF";
        InspectorDark.IsChecked = filters.Dark;
        foreach (var (preset, chip) in pdfPresetChips) chip.Classes.Set("selected-chip", preset.Filters == filters);
        StrengthLabel.Text = $"{filters.InvertStrength:P0}";
        BrightnessLabel.Text = $"{filters.Brightness:P0}";
        ContrastLabel.Text = $"{filters.Contrast:P0}";
        WarmthLabel.Text = $"{filters.Warmth:P0}";
        HueLabel.Text = $"{filters.Hue:+0;-0;0}°";
        GrayscaleLabel.Text = $"{filters.Grayscale:P0}";
        synchronizing = false;
    }

    private async Task PickFiles()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        { Title = "Open PDF", AllowMultiple = true, FileTypeFilter = [PdfType] });
        foreach (var file in files)
            if (file.TryGetLocalPath() is { } path) await OpenPath(path);
    }

    private async Task OpenPath(string path, int? page = null)
    {
        await opening.WaitAsync();
        try
        {
            SetStatus($"Opening {Path.GetFileName(path)}…");
            if (!await OpenWithPassword(path, page)) return;
            if (workspace.Active is { } document && document.Page != PrimaryPane.Page)
                JumpPrimary(document.Page);
            SetStatus("All changes saved");
            SaveSettings();
        }
        catch (Exception e) when (e is not OutOfMemoryException) { SetStatus($"Could not open PDF: {e.Message}"); }
        finally { opening.Release(); }
    }

    private static void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = DroppedFiles(e).Any() ? DragDropEffects.Copy : DragDropEffects.None;

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        foreach (var path in DroppedFiles(e).ToArray()) await OpenPath(path);
        e.Handled = true;
    }

    private static IEnumerable<string> DroppedFiles(DragEventArgs e) =>
        (e.DataTransfer.TryGetFiles() ?? []).Select(file => file.TryGetLocalPath()).OfType<string>()
            .Where(path => Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase));

    private void ShowRecent()
    {
        var menu = new ContextMenu();
        if (workspace.Recent.Count == 0)
            menu.Items.Add(new MenuItem { Header = "No recent files", IsEnabled = false });
        foreach (var path in workspace.Recent)
        {
            var item = new MenuItem { Header = Path.GetFileName(path) };
            ToolTip.SetTip(item, path);
            item.Click += async (_, _) => await OpenPath(path);
            menu.Items.Add(item);
        }
        menu.Open(RecentButton);
    }

    private void ShowMore()
    {
        var menu = new ContextMenu();
        var export = new MenuItem { Header = "Export flattened PDF…", IsEnabled = focusedPane.Document is not null && !exporting };
        export.Click += async (_, _) => await Export();
        var copy = new MenuItem { Header = "Copy selected text", IsEnabled = !string.IsNullOrEmpty(focusedPane.ActiveCanvas?.SelectedText) };
        copy.Click += async (_, _) => await CopyText();
        var undo = new MenuItem { Header = "Remove last annotation on page", IsEnabled = focusedPane.Document?.Annotations.Any(a => a.Page == focusedPane.Page) == true };
        undo.Click += (_, _) =>
        {
            if (focusedPane.Document is { } document)
                ChangeAnnotations(document, items => items.RemoveAt(items.FindLastIndex(a => a.Page == focusedPane.Page)));
        };
        var actual = new MenuItem { Header = "Actual size" };
        actual.Click += (_, _) => SetFit("Actual");
        var fullscreen = new MenuItem { Header = "Toggle full screen", InputGesture = new KeyGesture(Key.F11) };
        fullscreen.Click += (_, _) => ToggleFullScreen();
        var deck = new MenuItem { Header = "Export Study Deck (.md / .csv)…", IsEnabled = workspace.Active is not null };
        deck.Click += async (_, _) => await ExportStudyDeck();
        foreach (var item in new[] { copy, undo, actual, export, deck, fullscreen }) menu.Items.Add(item);
        menu.Open(MoreButton);
    }

    private async Task Export()
    {
        if (focusedPane.Document is not { } document || exporting) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export flattened PDF", SuggestedFileName = Path.GetFileNameWithoutExtension(document.Path) + "-annotated.pdf",
            DefaultExtension = "pdf", FileTypeChoices = [PdfType]
        });
        if (file?.TryGetLocalPath() is not { } path) return;

        exporting = true;
        var annotations = document.Annotations.ToArray();
        var pages = document.ExportOrder();
        try
        {
            SetStatus("Exporting annotated PDF…");
            var typeface = StudioTypeface.Annotations;
            await Task.Run(() => renderer.ExportFlattened(path, pages, annotations, typeface));
            SetStatus($"Exported {Path.GetFileName(path)}.");
        }
        catch (Exception e) when (e is not OutOfMemoryException) { SetStatus($"Export failed: {e.Message}"); }
        finally { exporting = false; }
    }

    private async Task CopyText()
    {
        var text = focusedPane.ActiveCanvas?.SelectedText;
        if (string.IsNullOrEmpty(text) || Clipboard is null) return;
        await Clipboard.SetTextAsync(text);
        SetStatus("Selected text copied.");
    }

    private async void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (HandleChromeShortcut(e)) { e.Handled = true; return; }
        if (e.Key == Key.F11 || (e.Key == Key.Escape && distractionFree))
        {
            ToggleFullScreen();
            e.Handled = true;
            return;
        }

        if (HandleReadingNavigationKeys(e)) return;
        if (await HandlePowerShortcut(e)) return;
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
        switch (e.Key)
        {
            case Key.O: e.Handled = true; await PickFiles(); break;
            case Key.W:
                if (workspace.Active is { } document) CloseDocument(document);
                e.Handled = true;
                break;
            case Key.Tab: workspace.NextTab(); e.Handled = true; break;
            case Key.F:
                if (distractionFree) ToggleFullScreen();
                ShowDrawer(2);
                Dispatcher.UIThread.Post(() => SearchBox.Focus());
                e.Handled = true;
                break;
            case Key.I: SetDark(!workspace.Filters.Dark); e.Handled = true; break;
            case Key.C when e.Source is not TextBox: e.Handled = true; await CopyText(); break;
        }
    }

    private void UpdateBackdrop()
    {
        var transparent = ActualTransparencyLevel == WindowTransparencyLevel.Mica ||
                          ActualTransparencyLevel == WindowTransparencyLevel.AcrylicBlur;
        Background = transparent ? Brushes.Transparent : AppChromeTheme.Brush("CanvasBrush");
        var surface = (AppChromeTheme.Brush("TitleBrush") as ISolidColorBrush)?.Color ?? Color.Parse(appTheme.Surface);
        TitleBar.Background = new SolidColorBrush(transparent ? Color.FromArgb(224, surface.R, surface.G, surface.B) : surface);
    }

    private void ToggleMaximized() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void ToggleFullScreen()
    {
        var enter = distractionFree = !distractionFree;
        if (enter) previousState = WindowState;
        WindowState = enter ? WindowState.FullScreen : previousState;
        Chrome.IsVisible = Ribbon.IsVisible = StatusBar.IsVisible = !enter;
        NavigationRail.IsVisible = !enter;
        AnimateDock(Sidebar, !enter && drawerOpen, drawerWidth, immediate: true);
        AnimateDock(FilterDrawer, !enter && FiltersButton.IsChecked == true, inspectorWidth, immediate: true);
        if (Content is Grid grid) grid.RowDefinitions[3].Height = new GridLength(enter ? 0 : 38);
    }

    private async Task<PromptResult?> Prompt(string title, string placeholder, string initial, bool multiline, bool canDelete = false)
    {
        var input = new TextBox { Text = initial, PlaceholderText = placeholder, AcceptsReturn = multiline,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = multiline ? 95 : 35 };
        var dialog = new Window { Title = title, Width = 395, SizeToContent = SizeToContent.Height,
            CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var accept = new Button { Content = "Save", Classes = { "accent" }, IsDefault = true };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, accept } };
        if (canDelete)
        {
            var delete = new Button { Content = "Delete" };
            delete.Click += (_, _) => dialog.Close(new PromptResult("", true));
            actions.Children.Insert(0, delete);
        }
        accept.Click += (_, _) => dialog.Close(new PromptResult(input.Text ?? "", false));
        cancel.Click += (_, _) => dialog.Close();
        dialog.Opened += (_, _) => input.Focus();
        dialog.Content = new StackPanel { Margin = new Thickness(18), Spacing = 14, Children = { input, actions } };
        return await dialog.ShowDialog<PromptResult?>(this);
    }

    private bool SaveSettings()
    {
        try
        {
            workspace.Save();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SetStatus(e.Message);
            return false;
        }
    }

    private void SetStatus(string message) => Status.Text = message;

    private sealed record PromptResult(string Text, bool Delete);
}

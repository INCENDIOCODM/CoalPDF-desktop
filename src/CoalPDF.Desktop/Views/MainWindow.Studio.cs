using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using CoalPDF.Core;
using CoalPDF.Desktop.Controls;
using CoalPDF.Desktop.ViewModels;

namespace CoalPDF.Desktop.Views;

public sealed partial class MainWindow
{
    private readonly AnnotationToolbarViewModel ink = new();
    private readonly Dictionary<ReaderTool, ToggleButton> inkButtons = [];
    private readonly List<(ThemePreset Preset, Button Chip)> pdfPresetChips = [];
    private int drawerMode;
    private bool drawerOpen = true;

    private void WireStudio()
    {
        foreach (var mode in new[] { ReadMode, InkMode, OrganizerMode })
            mode.Click += (_, _) => RefreshMode();
        HandTool.Click += (_, _) => { SelectTool.IsChecked = HandTool.IsChecked != true; ApplyAppearance(); };
        SelectTool.Click += (_, _) => { SelectTool.IsChecked = true; HandTool.IsChecked = false; ApplyAppearance(); };
        InspectorDark.Click += (_, _) => SetDark(InspectorDark.IsChecked == true);
        InspectorExport.Click += async (_, _) => await Export();
        CopyPage.Click += async (_, _) => await CopyPageText();
        Fullscreen.Click += (_, _) => ToggleFullScreen();
        SaveInk.Click += (_, _) => SaveAnnotations();

        foreach (var preset in ThemePresetService.BuiltIn)
            AddPreset(InspectorPresets, preset, ShortThemeName(preset.Name));

        foreach (var tool in new[] { ReaderTool.Highlight, ReaderTool.Pen, ReaderTool.TextBox, ReaderTool.Note, ReaderTool.Eraser })
        {
            var button = new ToggleButton { Content = ToolName(tool), IsChecked = tool == ink.Tool, Classes = { "icon-button" } };
            ToolTip.SetTip(button, ToolName(tool));
            button.Click += (_, _) => SelectInkTool(tool);
            inkButtons.Add(tool, button);
            InkButtons.Children.Add(button);
        }
        var shapes = Part<Button>(Ribbon, "Shapes");
        var shapeMenu = new MenuFlyout();
        foreach (var tool in new[] { ReaderTool.Marker, ReaderTool.Arrow, ReaderTool.Rectangle, ReaderTool.Ellipse, ReaderTool.Stamp })
        {
            var item = new MenuItem { Header = ToolName(tool) };
            item.Click += (_, _) => SelectInkTool(tool);
            shapeMenu.Items.Add(item);
        }
        shapes.Flyout = shapeMenu;

        foreach (var color in AnnotationToolbarViewModel.InkColors)
        {
            AddSwatch(InkSwatches, color);
            AddSwatch(InspectorSwatches, color);
        }
        InkWidth.PropertyChanged += (_, e) =>
        {
            if (e.Property == RangeBase.ValueProperty) SetInkStyle(ink.Style with { Width = (float)InkWidth.Value });
        };
        InkOpacity.PropertyChanged += (_, e) =>
        {
            if (e.Property == RangeBase.ValueProperty) SetInkStyle(ink.Style with { Opacity = (float)InkOpacity.Value });
        };
        Thinner.Click += (_, _) => InkWidth.Value = Math.Max(1, InkWidth.Value - 1);
        Thicker.Click += (_, _) => InkWidth.Value = Math.Min(12, InkWidth.Value + 1);

        RotateLeft.Click += (_, _) => Rotate(focusedPane, -90);
        RotateRight.Click += (_, _) => Rotate(focusedPane, 90);
        WireOrganizer();
        RefreshMode();
    }

    private void SelectInkTool(ReaderTool tool)
    {
        ink.Tool = tool;
        foreach (var pair in inkButtons) pair.Value.IsChecked = pair.Key == tool;
        Part<Button>(Ribbon, "Shapes").Classes.Set("active-tool", !inkButtons.ContainsKey(tool));
        StampChoice.IsVisible = tool == ReaderTool.Stamp;
        ApplyAppearance();
    }

    private void AddPreset(Panel panel, ThemePreset preset, string name)
    {
        var button = new Button { Content = name, Classes = { "theme-chip" } };
        ToolTip.SetTip(button, preset.Name);
        button.Click += (_, _) => SetFilters(preset.Filters);
        pdfPresetChips.Add((preset, button));
        panel.Children.Add(button);
    }

    private void AddSwatch(Panel panel, string color)
    {
        var button = new Button { Width = 20, Padding = new Thickness(1),
            Content = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.Parse(color)) } };
        Avalonia.Automation.AutomationProperties.SetName(button, $"Ink color {color}");
        ToolTip.SetTip(button, $"Ink color {color}");
        button.Click += (_, _) => SetInkStyle(ink.Style with { Color = color });
        panel.Children.Add(button);
    }

    private void SetInkStyle(AnnotationStyle style)
    {
        ink.Style = style;
        ApplyAppearance();
    }

    private void UpdateInkProperties(ReaderTool tool)
    {
        InkProperties.IsVisible = InkMode.IsChecked == true;
        ToolInfo.Text = tool switch
        {
            ReaderTool.Select when focusedPane.ActiveCanvas?.SelectedText is { Length: > 0 } selected =>
                $"{selected.Length} selected characters · Ctrl+C to copy",
            ReaderTool.Select => "Drag to select text · Ctrl+C to copy",
            ReaderTool.Hand => "Drag to pan the page",
            ReaderTool.Eraser => "Click an annotation to erase it",
            _ => ToolName(tool) + (ink.Style.Color is string color ? $"  {color}" : "")
        };
        WidthLabel.Text = $"Stroke thickness  {ink.Style.Width:0.#}";
        Part<TextBlock>(Ribbon, "RibbonInkWidth").Text = $"{ink.Style.Width:0.#}";
        OpacityLabel.Text = $"Opacity  {ink.Style.Opacity:P0}";
    }

    private static string ToolName(ReaderTool tool) => tool switch
    {
        ReaderTool.Highlight => "Highlight text", ReaderTool.Marker => "Highlighter",
        ReaderTool.Pen => "Pen", ReaderTool.Arrow => "Callout arrow", ReaderTool.TextBox => "Text box", ReaderTool.Note => "Sticky note",
        _ => tool.ToString()
    };

    private void RefreshMode()
    {
        ReadTools.IsVisible = ReadMode.IsChecked == true;
        InkTools.IsVisible = InkMode.IsChecked == true;
        OrganizerTools.IsVisible = OrganizerMode.IsChecked == true;
        Part<ScrollViewer>(Ribbon, "ContextToolsScroll").Offset = default;
        RefreshOrganizer();
        ApplyAppearance();
    }

    private void SetFit(string fit)
    {
        PrimaryPane.SetFit(fit);
        SecondaryPane.SetFit(fit);
    }

    private void SetContinuous(bool value)
    {
        workspace.Continuous = value;
        UpdateLayoutSelection();
        PrimaryPane.SetDocument(workspace.Active, PrimaryPane.Page, value);
        SecondaryPane.SetDocument(SecondaryPane.Document, SecondaryPane.Page, value);
    }

    private void Rotate(ReaderPane pane, int degrees)
    {
        if (pane.Document is not { } document) return;
        var rotation = PageRotation.Normalize(document.Rotations.GetValueOrDefault(pane.Page) + degrees);
        document.Rotations[pane.Page] = rotation;
        ApplyAppearance();
        SetStatus($"Page {pane.Page} rotated to {rotation}°");
    }

    private async Task OrganizePage(bool extract)
    {
        if (OrganizerPages.IsVisible)
        {
            if (extract) await SaveOrganizerPages(SelectedOrganizerPages(), "Extract selected pages");
            else DeleteOrganizerPages();
            return;
        }
        if (workspace.Active is not { } document || !extract && document.Count < 2) return;
        var page = PrimaryPane.Page;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = extract ? $"Extract page {page}" : $"Save a copy without page {page}",
            SuggestedFileName = Path.GetFileNameWithoutExtension(document.Path) + (extract ? $"-page-{page}.pdf" : "-edited.pdf"),
            DefaultExtension = "pdf",
            FileTypeChoices = [PdfType]
        });
        if (file?.TryGetLocalPath() is not { } target) return;
        var pages = extract ? [page] : document.Pages.Where(p => p != page).ToArray();
        var order = document.ExportOrder();
        var outputPages = pages.Select(number => order[number - 1]).ToArray();
        try
        {
            await Task.Run(() => PdfPageOrganizer.SaveCopy(target, outputPages));
            await OpenPath(target);
            SetStatus($"Saved {Path.GetFileName(target)}");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { SetStatus(ex.Message); }
    }

    private async Task CopyPageText()
    {
        if (focusedPane.Document is not { } document || Clipboard is null) return;
        try
        {
            var page = focusedPane.Page;
            var words = await Task.Run(() => document.GetWords(page));
            await Clipboard.SetTextAsync(string.Join(' ', words.Select(word => word.Text)));
            SetStatus(words.Length > 0 ? $"Page {page} text copied" : "This page has no selectable text");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { SetStatus(ex.Message); }
    }

    private void SaveAnnotations()
    {
        if (focusedPane.Document is { } document) ChangeAnnotations(document, _ => { });
    }

    private void WireNavigationRail()
    {
        var buttons = new[] { ThumbRail, OutlineRail, BookmarkRail, NotesRail };
        for (var index = 0; index < buttons.Length; index++)
        {
            var mode = index >= 2 ? index + 1 : index;
            buttons[index].Click += (_, _) =>
            {
                if (drawerOpen && drawerMode == mode) HideDrawer();
                else ShowDrawer(mode);
            };
        }
        CloseDrawer.Click += (_, _) => HideDrawer();
        BookmarkList.ItemTemplate = new FuncDataTemplate<int>((page, _) => new TextBlock { Text = $"Page {page}" });
        BookmarkList.SelectionChanged += (_, _) =>
        {
            if (!synchronizing && BookmarkList.SelectedItem is int page) JumpPrimary(page);
        };
        NotesList.ItemTemplate = new FuncDataTemplate<AnnotationItem>((note, _) =>
            new TextBlock { Text = note is null ? null : $"Page {note.Page} · {note.Text}", TextWrapping = TextWrapping.Wrap });
        NotesList.SelectionChanged += (_, _) =>
        {
            if (!synchronizing && NotesList.SelectedItem is AnnotationItem note) JumpPrimary(note.Page);
        };
        ToggleBookmark.Click += (_, _) =>
        {
            if (workspace.Active is not { } document) return;
            var pages = BookmarksFor(document).ToHashSet();
            if (!pages.Add(PrimaryPane.Page)) pages.Remove(PrimaryPane.Page);
            if (document.HasPageEdits) document.DraftBookmarks = pages.Order().ToArray();
            else workspace.Bookmarks[document.Path] = pages.Order().ToArray();
            RefreshAuxiliaryLists();
            UpdatePageDisplay();
            if (SaveSettings()) SetStatus("Bookmarks saved");
        };
    }

    private void ShowDrawer(int mode)
    {
        if (drawerMode != mode) DrawerFilter.Text = "";
        drawerMode = mode;
        drawerOpen = true;
        RefreshNavigation();
    }

    private void HideDrawer()
    {
        drawerOpen = false;
        RefreshNavigation();
    }

    private void RefreshNavigation()
    {
        AnimateDock(Sidebar, drawerOpen && !distractionFree, drawerWidth);
        DrawerTitle.Text = drawerMode switch { 1 => "Outline", 2 => "Search results", 3 => "Bookmarks", 4 => "Comments & notes", _ => "Pages" };
        ThumbRail.IsChecked = drawerOpen && drawerMode == 0;
        OutlineRail.IsChecked = drawerOpen && drawerMode == 1;
        BookmarkRail.IsChecked = drawerOpen && drawerMode == 3;
        NotesRail.IsChecked = drawerOpen && drawerMode == 4;
        DrawerFilter.IsVisible = drawerMode is 1 or 3 or 4;
        DrawerFilter.PlaceholderText = drawerMode switch { 3 => "Filter bookmarks", 4 => "Filter notes", _ => "Filter outline" };
        Thumbnails.IsVisible = drawerMode == 0;
        SearchPane.IsVisible = drawerMode == 2;
        RefreshOutline();
        RefreshAuxiliaryLists();
        BookmarkContents.IsVisible = drawerMode == 3;
        NotesList.IsVisible = drawerMode == 4;
        if (drawerMode == 0 && Thumbnails.ItemCount > 0) Thumbnails.ScrollIntoView(PrimaryPane.Page - 1);
    }

    private bool MatchesDrawerFilter(string? text) =>
        string.IsNullOrWhiteSpace(DrawerFilter.Text) ||
        text?.Contains(DrawerFilter.Text.Trim(), StringComparison.OrdinalIgnoreCase) == true;

    private void RefreshAuxiliaryLists()
    {
        var document = workspace.Active;
        DocumentMetadata.Text = document is null ? "No document open"
            : $"PDF {document.Metadata.Version:0.0}  ·  {document.Count} pages\n{document.Metadata.FileSize / 1024d:N1} KB";
        Part<Border>(Sidebar, "MetadataCard").IsVisible = document is null;
        ToolTip.SetTip(DrawerTitle, document is null ? null : DocumentMetadata.Text);
        var wasSynchronizing = synchronizing;
        synchronizing = true;
        BookmarkList.ItemsSource = document is null ? [] : BookmarksFor(document)
            .Where(page => page > 0 && page <= document.Count && (drawerMode != 3 || MatchesDrawerFilter($"Page {page}"))).ToArray();
        ToggleBookmark.IsEnabled = document is not null;
        NotesList.ItemsSource = document?.Annotations.Where(a => a.Kind is AnnotationKind.Note or AnnotationKind.TextBox)
            .Where(a => drawerMode != 4 || MatchesDrawerFilter(a.Text) || MatchesDrawerFilter($"Page {a.Page}"))
            .OrderBy(a => a.Page).ToArray() ?? [];
        synchronizing = wasSynchronizing;
        SaveInk.IsEnabled = InspectorExport.IsEnabled = CopyPage.IsEnabled = document is not null;
    }
}

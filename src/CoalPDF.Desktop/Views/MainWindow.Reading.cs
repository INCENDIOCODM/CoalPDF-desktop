using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using CoalPDF.Core;
using CoalPDF.Desktop.Controls;
using CoalPDF.Desktop.ViewModels;
using CoalPDF.Desktop.Views.Overlays;

namespace CoalPDF.Desktop.Views;

public sealed partial class MainWindow
{
    private SelectionToolbar? selectionToolbar;
    private CancellationTokenSource? outlineRequest;
    private DocumentTabViewModel? outlineOwner;
    private OutlineEntry[]? outlineShown;
    private OutlineEntry[] outlineSections = [];
    private OutlineEntry? activeOutlineSection;
    private int activeOutlinePage;

    private void DismissSelectionToolbar()
    {
        if (selectionToolbar is not { } toolbar) return;
        selectionToolbar = null;
        toolbar.IsHitTestVisible = false;
        toolbar.Opacity = 0;
        var overlay = View<Canvas>("ReadingOverlays");
        Avalonia.Threading.DispatcherTimer.RunOnce(() => overlay.Children.Remove(toolbar), TimeSpan.FromMilliseconds(140));
    }

    private void OnReadingPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (selectionToolbar is { } toolbar && e.Source is Visual source &&
            source != toolbar && !source.GetVisualAncestors().Contains(toolbar))
            DismissSelectionToolbar();

        var mouse = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        if (mouse is not (PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton2Pressed)) return;
        MoveThroughHistory(mouse == PointerUpdateKind.XButton2Pressed);
        e.Handled = true;
    }

    private bool HandleReadingNavigationKeys(KeyEventArgs e)
    {
        if (e.Source is TextBox || e.Source is Visual source && source.FindAncestorOfType<TextBox>() is not null) return false;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt) && e.Key is Key.Left or Key.Right)
        {
            MoveThroughHistory(e.Key == Key.Right);
            return e.Handled = true;
        }
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return false;
        switch (e.Key)
        {
            case Key.OemPlus or Key.Add: focusedPane.SmoothZoomIn(); break;
            case Key.OemMinus or Key.Subtract: focusedPane.SmoothZoomOut(); break;
            case Key.D0 or Key.NumPad0: focusedPane.SmoothZoomReset(); break;
            default: return false;
        }
        DismissSelectionToolbar();
        return e.Handled = true;
    }

    private void Jump(ReaderPane pane, int page, PagePoint? anchor)
    {
        if (pane.Document is not { } document) return;
        page = Math.Clamp(page, 1, document.Count);
        if (page != pane.Page || anchor.HasValue || selectedMatch is not null)
            document.ReadingHistory.Record(pane.CapturePosition());
        DismissSelectionToolbar();
        pane.GoTo(page, anchor);
    }

    private void MoveThroughHistory(bool forward)
    {
        var pane = focusedPane;
        if (pane.Document is not { } document) return;
        var position = pane.CapturePosition();
        var destination = forward ? document.ReadingHistory.Forward(position) : document.ReadingHistory.Back(position);
        if (destination is not { } target) return;
        DismissSelectionToolbar();
        selectedMatch = null;
        SearchResults.SelectedIndex = -1;
        if (pane == PrimaryPane && Outline.SelectedItem is OutlineEntry selected && selected.Page != target.Page)
            Outline.SelectedItem = null;
        ApplyAppearance();
        pane.RestorePosition(target);
    }

    private void ConfigureOutline()
    {
        Outline.ItemTemplate = new FuncTreeDataTemplate<OutlineEntry>((entry, _) =>
        {
            if (entry is null) return new TextBlock();
            var title = new TextBlock { Text = entry.Title, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(title, entry.Title);
            var page = new TextBlock { Text = entry.Page > 0 ? entry.Page.ToString() : "", Classes = { "muted" },
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            Grid.SetColumn(page, 1);
            return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                ColumnSpacing = 3, Children = { title, page } };
        }, entry => entry?.Children ?? []);
        Outline.SelectionChanged += async (_, _) =>
        {
            if (synchronizing || Outline.SelectedItem is not OutlineEntry item || item.Page == 0 ||
                workspace.Active is not { } document) return;
            PagePoint? anchor = null;
            try { anchor = await Task.Run(() => document.ResolveOutlineAnchor(item)); }
            catch (Exception e) when (e is not OutOfMemoryException) { SetStatus(e.Message); }
            if (workspace.Active == document && Equals(Outline.SelectedItem, item)) JumpPrimary(item.Page, anchor: anchor);
        };
        Outline.LayoutUpdated += (_, _) =>
        {
            UpdateOutlineHighlight();
            if (drawerMode != 1 || string.IsNullOrWhiteSpace(DrawerFilter.Text)) return;
            foreach (var row in Outline.GetVisualDescendants().OfType<TreeViewItem>().ToArray())
                if (row.ItemCount > 0 && !row.IsExpanded) row.IsExpanded = true;
        };
    }

    private void RefreshOutline()
    {
        var document = workspace.Active;
        var badge = Part<Border>(OutlinePane, "OutlineBadge");
        OutlinePane.IsVisible = drawerMode == 1;
        if (outlineOwner != document)
        {
            outlineRequest?.Cancel();
            outlineRequest = null;
            outlineOwner = document;
            outlineShown = null;
        }
        if (drawerMode != 1)
        {
            OutlineEmpty.IsVisible = false;
            return;
        }

        var raw = document is null ? [] : document.Outline.Length > 0 ? document.Outline : document.SmartOutline;
        if (!ReferenceEquals(outlineShown, raw) || Outline.ItemsSource is null)
        {
            outlineShown = raw;
            var roots = document?.MapOutline(raw ?? []) ?? [];
            var filtered = string.IsNullOrWhiteSpace(DrawerFilter.Text) ? roots : FilterOutline(roots).ToArray();
            outlineSections = Flatten(filtered).Where(entry => entry.Page > 0).OrderBy(entry => entry.Page).ToArray();
            activeOutlinePage = 0;
            Outline.ItemsSource = filtered;
        }

        var smart = document is { Outline.Length: 0 };
        badge.IsVisible = smart && Outline.ItemCount > 0;
        OutlineEmpty.IsVisible = Outline.ItemCount == 0;
        OutlineEmpty.Text = document is null ? "Open a PDF to view its outline." :
            smart && document.SmartOutline is null ? "Looking for headings…" :
            !string.IsNullOrWhiteSpace(DrawerFilter.Text) ? "No matching headings." : "No headings found in the text layer.";
        if (smart && document!.SmartOutline is null && outlineRequest is null) BuildOutlineAsync(document);
    }

    private IEnumerable<OutlineEntry> FilterOutline(IEnumerable<OutlineEntry> roots)
    {
        foreach (var entry in roots)
        {
            if (MatchesDrawerFilter(entry.Title) || MatchesDrawerFilter($"Page {entry.Page}"))
            {
                yield return entry;
                continue;
            }

            var children = FilterOutline(entry.Children ?? []).ToArray();
            if (children.Length > 0) yield return entry with { Children = children };
        }
    }

    private async void BuildOutlineAsync(DocumentTabViewModel document)
    {
        using var request = new CancellationTokenSource();
        outlineRequest = request;
        try
        {
            var headings = await Task.Run(() => document.Text.BuildSmartOutline(request.Token), request.Token);
            if (!request.IsCancellationRequested) document.SmartOutline = headings;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            document.SmartOutline = [];
            SetStatus($"Could not read headings: {ex.Message}");
        }
        finally
        {
            if (ReferenceEquals(outlineRequest, request))
            {
                outlineRequest = null;
                RefreshOutline();
            }
        }
    }

    private void UpdateOutlineHighlight()
    {
        if (drawerMode != 1) return;
        var page = PrimaryPane.Page;
        if (activeOutlinePage != page)
        {
            activeOutlinePage = page;
            activeOutlineSection = outlineSections.LastOrDefault(entry => entry.Page <= page);
        }
        var active = Outline.SelectedItem is OutlineEntry selected && selected.Page == page ? selected : activeOutlineSection;
        foreach (var item in Outline.GetVisualDescendants().OfType<TreeViewItem>())
            item.Classes.Set("section-active", active is not null && ReferenceEquals(item.DataContext, active));
    }

    private static IEnumerable<OutlineEntry> Flatten(IEnumerable<OutlineEntry> entries)
    {
        foreach (var item in entries)
        {
            yield return item;
            if (item.Children is not null)
                foreach (var child in Flatten(item.Children)) yield return child;
        }
    }

    private int[] BookmarksFor(DocumentTabViewModel document) =>
        document.DraftBookmarks ?? workspace.Bookmarks.GetValueOrDefault(document.Path, []);

    private async Task ExportStudyDeck()
    {
        if (workspace.Active is not { } document) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export Study Deck", DefaultExtension = "md",
            SuggestedFileName = Path.GetFileNameWithoutExtension(document.Path) + "-deck.md",
            FileTypeChoices = [new("Markdown") { Patterns = ["*.md"] }, new("CSV") { Patterns = ["*.csv"] }]
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        var notes = document.Annotations.ToArray();
        try
        {
            var format = Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase);
            var deck = await Task.Run(() => StudyNotesExporter.CreateDeck(notes, document.GetWords, format));
            await File.WriteAllTextAsync(path, deck);
            SetStatus("Study deck exported");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { SetStatus(ex.Message); }
    }
}

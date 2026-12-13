using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CoalPDF.Core;
using CoalPDF.Desktop.Assets;
using CoalPDF.Desktop.Controls;
using CoalPDF.Desktop.ViewModels;

namespace CoalPDF.Desktop.Views;

public sealed partial class MainWindow
{
    private readonly Dictionary<DocumentTabViewModel, OrganizerDraft> organizerDrafts = [];
    private readonly Dictionary<Control, int> dockVersions = [];

    private sealed class OrganizerDraft
    {
        public List<DocumentPageSlot> Slots { get; } = [];
        public HashSet<Guid> Selected { get; } = [];
        public Guid? SelectionOrigin { get; set; }
    }

    private sealed class PageDrag(Button source, Guid id, Point start)
    {
        public Button Source { get; } = source;
        public Guid Id { get; } = id;
        public Point Start { get; } = start;
        public Border? Ghost { get; set; }
        public Border? DropSlot { get; set; }
        public RenderTargetBitmap? Snapshot { get; set; }
        public Guid? Target { get; set; }
        public Point Last { get; set; }
    }

    private PageDrag? pageDrag;
    private int slotAnimation;
    private bool organizerGrid = true;

    private OrganizerDraft? CurrentDraft
    {
        get
        {
            if (workspace.Active is not { } document) return null;
            if (organizerDrafts.TryGetValue(document, out var draft)) return draft;
            organizerDrafts.Add(document, draft = new());
            draft.Slots.AddRange(document.PageOrder);
            if (draft.Slots.Count > 0)
            {
                var selected = draft.Slots[Math.Clamp(document.Page - 1, 0, draft.Slots.Count - 1)].Id;
                draft.SelectionOrigin = selected;
                draft.Selected.Add(selected);
            }
            return draft;
        }
    }

    private void WireOrganizer()
    {
        RotateSelected.Click += (_, _) => RotateOrganizer(90);
        Part<Button>(Ribbon, "RotateSelectedLeft").Click += (_, _) => RotateOrganizer(-90);
        Part<Button>(Ribbon, "MergePages").Click += async (_, _) => await MergePdf();
        Part<Button>(Ribbon, "SelectAllPages").Click += (_, _) =>
        {
            if (CurrentDraft is not { } draft) return;
            organizerGrid = true;
            draft.Selected.UnionWith(draft.Slots.Select(slot => slot.Id));
            RefreshOrganizer();
            SetStatus($"{draft.Selected.Count} pages selected");
        };

        var actions = new MenuFlyout();
        AddAction("Duplicate selected pages", () => { DuplicateOrganizerPages(); return Task.CompletedTask; });
        AddAction("Save organized copy…", SaveOrganizedCopy);
        AddAction("Toggle thumbnail grid", () => { organizerGrid = !organizerGrid; RefreshOrganizer(); return Task.CompletedTask; });
        Part<Button>(Ribbon, "PageActions").Flyout = actions;
        void AddAction(string caption, Func<Task> action)
        {
            var item = new MenuItem { Header = caption };
            item.Click += async (_, _) => await action();
            actions.Items.Add(item);
        }
        ExtractPage.Click += async (_, _) => await OrganizePage(extract: true);
        DeletePage.Click += async (_, _) => await OrganizePage(extract: false);
        OrganizerPages.ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel());
        OrganizerPages.AddHandler(PointerMovedEvent, OnOrganizerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        OrganizerPages.AddHandler(PointerReleasedEvent, OnOrganizerReleased, RoutingStrategies.Tunnel);
        OrganizerPages.PointerCaptureLost += (_, e) => { if (e.Source == OrganizerPages) CancelPageDrag(); };
        OrganizerPages.ItemTemplate = new FuncDataTemplate<DocumentPageSlot[]>((row, _) =>
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            if (row is null) return panel;
            foreach (var slot in row)
            {
                if (workspace.Active is not { } active || CurrentDraft is not { } draft) continue;
                var number = draft.Slots.FindIndex(item => item.Id == slot.Id) + 1;
                var rotation = slot.Rotation + active.Rotations.GetValueOrDefault(number);
                var thumbnail = new PdfPageCanvas { Thumbnail = true, PreviewRotation = rotation, HorizontalAlignment = HorizontalAlignment.Center };
                void Size() => thumbnail.Configure(116, 145, 1, "Page", workspace.Filters);
                thumbnail.Load(active, number, slot);
                Size();
                thumbnail.PageSized += Size;
                var label = new TextBlock { Text = $"Page {number}", MaxWidth = 116,
                    TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center };
                ToolTip.SetTip(label, $"{slot.Owner.Title} · original page {slot.Page}");
                var tile = new Button
                {
                    Tag = slot.Id, Width = 142, Height = 175, Classes = { "organizer-card" },
                    Content = new StackPanel { Spacing = 4, Children = { thumbnail, label } }
                };
                tile.Classes.Set("organizer-selected", draft.Selected.Contains(slot.Id));
                var modifiers = KeyModifiers.None;
                tile.AddHandler(PointerPressedEvent, (_, e) =>
                {
                    if (!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) return;
                    modifiers = e.KeyModifiers;
                    pageDrag = new(tile, slot.Id, e.GetPosition(View<Canvas>("ReadingOverlays")));
                }, RoutingStrategies.Tunnel);
                tile.Click += (_, _) => SelectOrganizerSlot(slot.Id, modifiers);
                panel.Children.Add(tile);
            }
            return panel;
        });
    }

    private void SelectOrganizerSlot(Guid id, KeyModifiers keys)
    {
        if (CurrentDraft is not { } draft) return;
        var control = keys.HasFlag(KeyModifiers.Control);
        var found = draft.Slots.FindIndex(item => item.Id == id);
        var anchor = draft.SelectionOrigin is Guid origin ? draft.Slots.FindIndex(item => item.Id == origin) : -1;
        if (keys.HasFlag(KeyModifiers.Shift) && found >= 0 && anchor >= 0)
        {
            if (!control) draft.Selected.Clear();
            draft.Selected.UnionWith(PageReordering.Range(draft.Slots, anchor, found).Select(slot => slot.Id));
        }
        else
        {
            if (!control) draft.Selected.Clear();
            if (!draft.Selected.Add(id)) draft.Selected.Remove(id);
            draft.SelectionOrigin = id;
        }
        foreach (var tile in VisibleOrganizerTiles())
            if (tile.Tag is Guid key) tile.Classes.Set("organizer-selected", draft.Selected.Contains(key));
        SetStatus($"{draft.Selected.Count} pages selected");
    }

    private IEnumerable<Button> VisibleOrganizerTiles() =>
        OrganizerPages.GetVisualDescendants().OfType<Button>().Where(button => button.Tag is Guid);

    private void OnOrganizerMoved(object? sender, PointerEventArgs e)
    {
        var drag = pageDrag;
        if (drag is null || !e.GetCurrentPoint(OrganizerPages).Properties.IsLeftButtonPressed) return;
        var overlay = View<Canvas>("ReadingOverlays");
        var position = e.GetPosition(overlay);
        if (drag.Ghost is null)
        {
            var delta = position - drag.Start;
            if (Math.Abs(delta.X) + Math.Abs(delta.Y) < 7) return;
            e.Pointer.Capture(OrganizerPages);
            var size = drag.Source.Bounds.Size;
            Control content;
            try
            {
                drag.Snapshot = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height)));
                drag.Snapshot.Render(drag.Source);
                content = new Image { Source = drag.Snapshot };
            }
            catch (InvalidOperationException)
            {
                content = new TextBlock { Text = "Move page", HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center };
            }
            drag.Ghost = new Border
            {
                Width = size.Width, Height = size.Height, Opacity = .92, IsHitTestVisible = false,
                Background = AppChromeTheme.Brush("RaisedBrush"), BorderBrush = AppChromeTheme.Brush("AccentBrush"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
                BoxShadow = BoxShadows.Parse("0 10 24 0 #99000000"), RenderTransform = new ScaleTransform(1.04, 1.04),
                Child = content
            };
            drag.DropSlot = new Border
            {
                Width = size.Width, Height = size.Height, IsVisible = false, IsHitTestVisible = false,
                Background = AppChromeTheme.Brush("ActiveBrush"),
                BorderBrush = AppChromeTheme.Brush("AccentBrush"), BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(7), BoxShadow = BoxShadows.Parse("0 0 12 0 #7036B5BD"),
                Child = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                    Foreground = AppChromeTheme.Brush("AccentInkBrush"), Margin = new Thickness(4), FontWeight = FontWeight.SemiBold }
            };
            overlay.Children.Add(drag.DropSlot);
            overlay.Children.Add(drag.Ghost);
            drag.Source.Opacity = .22;
            drag.Last = position;
            void Frame(TimeSpan _)
            {
                if (!ReferenceEquals(pageDrag, drag) || drag.Ghost is not { } ghost) return;
                var offset = drag.Last - new Point(Canvas.GetLeft(ghost) + ghost.Width / 2, Canvas.GetTop(ghost) + 34);
                Canvas.SetLeft(ghost, Canvas.GetLeft(ghost) + offset.X * .65);
                Canvas.SetTop(ghost, Canvas.GetTop(ghost) + offset.Y * .65);
                RequestAnimationFrame(Frame);
            }
            Canvas.SetLeft(drag.Ghost, position.X - size.Width / 2);
            Canvas.SetTop(drag.Ghost, position.Y - 34);
            RequestAnimationFrame(Frame);
        }

        drag.Last = position;
        var viewport = new Rect(OrganizerPages.Bounds.Size);
        var relative = e.GetPosition(OrganizerPages);
        if (viewport.Contains(relative))
        {
            if (OrganizerPages.Scroll is ScrollViewer scroll)
            {
                if (relative.Y < 28) scroll.Offset -= new Vector(0, 16);
                else if (relative.Y > viewport.Height - 28) scroll.Offset += new Vector(0, 16);
            }
            var bounds = TilePositions(overlay, original: true);
            var target = bounds.MinBy(item =>
                Math.Pow(item.Value.X + drag.Source.Bounds.Width / 2 - position.X, 2) +
                Math.Pow(item.Value.Y + drag.Source.Bounds.Height / 2 - position.Y, 2)).Key;
            if (target != Guid.Empty && target != drag.Target)
            {
                drag.Target = target;
                PreviewDrop(drag, bounds);
            }
        }
        e.Handled = true;
    }

    private Dictionary<Guid, Point> TilePositions(Control host, bool original)
    {
        var result = new Dictionary<Guid, Point>();
        foreach (var tile in VisibleOrganizerTiles())
        {
            if (tile.Tag is not Guid id || tile.TranslatePoint(default, host) is not { } position) continue;
            if (original && tile.RenderTransform is TranslateTransform translate)
                position -= new Vector(translate.X, translate.Y);
            result[id] = position;
        }
        return result;
    }

    private void PreviewDrop(PageDrag drag, Dictionary<Guid, Point> positions)
    {
        if (CurrentDraft is not { } draft || drag.Target is not Guid target) return;
        var sourceIndex = draft.Slots.FindIndex(slot => slot.Id == drag.Id);
        var targetIndex = draft.Slots.FindIndex(slot => slot.Id == target);
        if (sourceIndex < 0 || targetIndex < 0) return;
        var preview = PageReordering.Move(draft.Slots, sourceIndex, targetIndex);
        if (drag.DropSlot is { } drop)
        {
            drop.IsVisible = sourceIndex != targetIndex && positions.TryGetValue(target, out _);
            if (drop.IsVisible && positions.TryGetValue(target, out var location))
            {
                Canvas.SetLeft(drop, location.X);
                Canvas.SetTop(drop, location.Y);
                if (drop.Child is TextBlock label) label.Text = $"Drop at page {targetIndex + 1}";
            }
        }
        var destinations = preview.Select((slot, index) => (slot.Id, Original: draft.Slots[index].Id))
            .ToDictionary(item => item.Id, item => item.Original);
        var moves = new List<(Button Tile, Vector From, Vector To)>();
        foreach (var tile in VisibleOrganizerTiles())
        {
            if (tile.Tag is not Guid id || !positions.TryGetValue(id, out var origin)) continue;
            var from = tile.RenderTransform is TranslateTransform transform ? new Vector(transform.X, transform.Y) : default;
            var to = id != drag.Id && destinations.TryGetValue(id, out var slot) && positions.TryGetValue(slot, out var other)
                ? other - origin : default;
            moves.Add((tile, from, to));
        }
        AnimateSlots(moves);
    }

    private void AnimateSlots(IReadOnlyList<(Button Tile, Vector From, Vector To)> moves)
    {
        var version = ++slotAnimation;
        TimeSpan? start = null;
        void Frame(TimeSpan now)
        {
            if (version != slotAnimation) return;
            start ??= now;
            var t = Math.Clamp((now - start.Value).TotalSeconds / .2, 0, 1);
            var eased = 1 - Math.Pow(1 - t, 3);
            foreach (var (tile, from, to) in moves)
            {
                var value = from + (to - from) * eased;
                tile.RenderTransform = new TranslateTransform(value.X, value.Y);
            }
            if (t < 1) RequestAnimationFrame(Frame);
        }
        RequestAnimationFrame(Frame);
    }

    private void OnOrganizerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (pageDrag is not { Ghost: not null } drag)
        {
            pageDrag = null;
            return;
        }

        e.Handled = true;
        var overlay = View<Canvas>("ReadingOverlays");
        var positions = TilePositions(overlay, original: false);
        if (drag.Target == drag.Id) positions.Remove(drag.Id);
        else if (drag.Ghost is { } ghost)
            positions[drag.Id] = new Point(Canvas.GetLeft(ghost), Canvas.GetTop(ghost));
        var inside = new Rect(OrganizerPages.Bounds.Size).Contains(e.GetPosition(OrganizerPages));
        CancelPageDrag();
        e.Pointer.Capture(null);
        if (!inside || drag.Target is not Guid target || drag.Id == target || CurrentDraft is not { } draft) return;
        var from = draft.Slots.FindIndex(slot => slot.Id == drag.Id);
        var to = draft.Slots.FindIndex(slot => slot.Id == target);
        if (from < 0 || to < 0) return;
        var reordered = PageReordering.Move(draft.Slots, from, to);
        draft.Slots.Clear();
        draft.Slots.AddRange(reordered);
        CommitPageOrder(draft);

        Dispatcher.UIThread.Post(() =>
        {
            var current = TilePositions(overlay, original: true);
            var moving = new List<(Button Tile, Vector From, Vector To)>();
            foreach (var tile in VisibleOrganizerTiles())
                if (tile.Tag is Guid id && positions.TryGetValue(id, out var before) && current.TryGetValue(id, out var after))
                {
                    var offset = before - after;
                    tile.RenderTransform = new TranslateTransform(offset.X, offset.Y);
                    moving.Add((tile, offset, default));
                }
            AnimateSlots(moving);
        }, DispatcherPriority.Loaded);
    }

    private void CancelPageDrag()
    {
        if (pageDrag is not { } drag) return;
        pageDrag = null;
        if (drag.Ghost is not { } ghost) return;
        slotAnimation++;
        drag.Source.Opacity = 1;
        var overlay = View<Canvas>("ReadingOverlays");
        overlay.Children.Remove(ghost);
        if (drag.DropSlot is { } drop) overlay.Children.Remove(drop);
        drag.Snapshot?.Dispose();
        foreach (var tile in VisibleOrganizerTiles())
        {
            tile.RenderTransform = null;
        }
    }

    private void CommitPageOrder(OrganizerDraft draft)
    {
        if (workspace.Active is not { } document) return;
        var rotationById = document.PageOrder.Select((slot, i) => (slot.Id, Angle: document.Rotations.GetValueOrDefault(i + 1)))
            .ToDictionary(item => item.Id, item => item.Angle);
        for (var i = 0; i < draft.Slots.Count; i++)
        {
            var slot = draft.Slots[i];
            var rotation = rotationById.GetValueOrDefault(slot.CopiedFrom ?? slot.Id);
            if (rotationById.TryGetValue(slot.Id, out var own)) rotation = own;
            draft.Slots[i] = slot with { Rotation = PageRotation.Normalize(slot.Rotation + rotation) };
        }
        var offset = (OrganizerPages.Scroll as ScrollViewer)?.Offset;
        document.ApplyPageOrder(draft.Slots, BookmarksFor(document));
        undo.Remove(document);
        redo.Remove(document);
        RefreshDocument();
        if (offset is { } previous)
            Dispatcher.UIThread.Post(() =>
            {
                if (OrganizerPages.Scroll is ScrollViewer scroll) scroll.Offset = previous;
            }, DispatcherPriority.Loaded);
        SetStatus("Organized preview updated · use Save copy to keep it");
    }

    private void RefreshOrganizer()
    {
        var doc = workspace.Active;
        var grid = OrganizerMode.IsChecked == true && organizerGrid && doc is not null;
        OrganizerPages.IsVisible = grid;
        ReadingGrid.IsVisible = doc is not null && !grid;
        OrganizerPages.ItemsSource = grid ? CurrentDraft?.Slots.Chunk(4).ToArray() : null;
        RotateSelected.IsEnabled = ExtractPage.IsEnabled = doc is not null;
        Part<Button>(Ribbon, "SelectAllPages").IsEnabled = doc is not null;
        Part<Button>(Ribbon, "RotateSelectedLeft").IsEnabled = doc is not null;
        DeletePage.IsEnabled = grid || doc?.Count > 1;
    }

    private OrganizerPage[] SelectedOrganizerPages()
    {
        var draft = CurrentDraft;
        if (draft is null || workspace.Active is not { } document) return [];
        return draft.Slots.Select((slot, i) => (slot, i)).Where(item => draft.Selected.Contains(item.slot.Id))
            .Select(item => item.slot.Export(document.Rotations.GetValueOrDefault(item.i + 1))).ToArray();
    }

    private void RotateOrganizer(int angle)
    {
        if (!OrganizerPages.IsVisible) { Rotate(PrimaryPane, angle); return; }
        if (CurrentDraft is not { Selected.Count: > 0 } draft) return;
        for (var i = 0; i < draft.Slots.Count; i++)
        {
            var slot = draft.Slots[i];
            if (draft.Selected.Contains(slot.Id))
                draft.Slots[i] = slot with { Rotation = PageRotation.Normalize(slot.Rotation + angle) };
        }
        CommitPageOrder(draft);
    }

    private void DuplicateOrganizerPages()
    {
        if (CurrentDraft is not { } draft) return;
        var selected = draft.Selected.ToHashSet();
        for (var i = draft.Slots.Count - 1; i >= 0; i--)
        {
            var slot = draft.Slots[i];
            if (selected.Contains(slot.Id)) draft.Slots.Insert(i + 1, slot with { Id = Guid.NewGuid(), CopiedFrom = slot.Id });
        }
        organizerGrid = true;
        if (selected.Count > 0) CommitPageOrder(draft);
    }

    private void DeleteOrganizerPages()
    {
        if (CurrentDraft is not { } draft || draft.Selected.Count == 0) return;
        if (draft.Selected.Count >= draft.Slots.Count) { SetStatus("Leave at least one page in the PDF"); return; }
        draft.Slots.RemoveAll(slot => draft.Selected.Contains(slot.Id));
        draft.Selected.Clear();
        draft.SelectionOrigin = null;
        CommitPageOrder(draft);
    }

    private async Task MergePdf()
    {
        if (CurrentDraft is not { } draft) return;
        var initialCount = draft.Slots.Count;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            { Title = "Merge PDF", AllowMultiple = true, FileTypeFilter = [PdfType] });
        foreach (var file in files)
        {
            if (file.TryGetLocalPath() is not { } path) continue;
            try
            {
                var owner = workspace.Documents.FirstOrDefault(doc => doc.Path == path);
                if (owner is null)
                {
                    var text = new PdfSearchService(path);
                    owner = new(path, await Task.Run(text.Inspect), text, []);
                }
                var source = owner;
                draft.Slots.AddRange(source.PageOrder.ToArray().Select(slot => slot with { Id = Guid.NewGuid(), CopiedFrom = null }));
            }
            catch (Exception ex) { SetStatus(ex.Message); }
        }
        if (CurrentDraft != draft || initialCount == draft.Slots.Count) return;
        OrganizerMode.IsChecked = true;
        organizerGrid = true;
        CommitPageOrder(draft);
        RefreshMode();
    }

    private Task SaveOrganizedCopy()
    {
        if (CurrentDraft is not { } draft) return Task.CompletedTask;
        return SaveOrganizerPages(workspace.Active!.ExportOrder(), "Save organized PDF");
    }

    private async Task SaveOrganizerPages(OrganizerPage[] pages, string title)
    {
        if (workspace.Active is not { } document || pages.Length == 0) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title, DefaultExtension = "pdf", FileTypeChoices = [PdfType],
            SuggestedFileName = Path.GetFileNameWithoutExtension(document.Path) + "-organized.pdf"
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        try
        {
            await Task.Run(() => PdfPageOrganizer.SaveCopy(path, pages));
            await OpenPath(path);
        }
        catch (Exception ex) { SetStatus(ex.Message); }
    }

    private static string ShortThemeName(string theme) => theme switch
    {
        "AMOLED Pure Black" => "AMOLED", "Midnight Slate" => "Slate", "Nordic Frost" => "Nordic",
        "Warm Sepia Night" => "Sepia", "Amber Eye-Care (Zero Blue)" => "Amber", "Forest Matcha Dark" => "Forest",
        "Catppuccin Mocha" => "Mocha", "Solarized Dark" => "Solarized", "E-Ink Matte Daylight" => "E-Ink",
        "Original Unfiltered PDF" => "Original", _ => theme
    };

    private int AdjacentPage(int direction)
    {
        var page = PrimaryPane.Page;
        if (PageStep == 1) return page + direction;
        if (coverOffset && ((direction > 0 && page == 1) || (direction < 0 && page == 2))) return page + direction;
        return page + direction * PageStep;
    }

    private void AnimateDock(Control dock, bool show, double width, bool immediate = false)
    {
        var column = GetDockColumn(dock);
        var splitter = dock == Sidebar ? DrawerSplitter : InspectorSplitter;
        var minimum = dock == Sidebar ? 160 : 220;
        var target = show ? width : 0;
        if (!immediate && dock.IsVisible == show && Math.Abs(column.Width.Value - target) < .1) return;
        var version = dockVersions.GetValueOrDefault(dock) + 1;
        dockVersions[dock] = version;
        var from = column.Width.Value;
        var startOpacity = dock.IsVisible ? dock.Opacity : 0;
        var splitterWasVisible = splitter.IsVisible;
        dock.ClipToBounds = true;
        dock.IsVisible = true;
        splitter.IsVisible = show || splitterWasVisible;
        column.MinWidth = 0;

        void Finish()
        {
            dock.IsVisible = splitter.IsVisible = show;
            column.Width = new(target);
            column.MinWidth = show ? minimum : 0;
            dock.Opacity = show ? 1 : 0;
        }

        if (immediate || !IsVisible)
        {
            Finish();
            return;
        }

        TimeSpan? start = null;
        void Frame(TimeSpan now)
        {
            if (dockVersions.GetValueOrDefault(dock) != version) return;
            start ??= now;
            var t = Math.Clamp((now - start.Value).TotalSeconds / .2, 0, 1);
            var eased = 1 - Math.Pow(1 - t, 3);
            column.Width = new(from + (target - from) * eased);
            dock.Opacity = startOpacity + ((show ? 1 : 0) - startOpacity) * eased;
            if (t < 1) RequestAnimationFrame(Frame);
            else Finish();
        }
        RequestAnimationFrame(Frame);
    }
}

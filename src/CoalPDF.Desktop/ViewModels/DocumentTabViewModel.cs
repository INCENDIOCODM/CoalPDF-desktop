using CommunityToolkit.Mvvm.ComponentModel;
using CoalPDF.Core;

namespace CoalPDF.Desktop.ViewModels;

public sealed record DocumentPageSlot(Guid Id, DocumentTabViewModel Owner, int Page, int Rotation = 0, Guid? CopiedFrom = null)
{
    public OrganizerPage Export(int extraRotation = 0) =>
        new(Owner.Path, Page, PageRotation.Normalize(Rotation + extraRotation), Owner.Password);
}

public sealed partial class DocumentTabViewModel : ObservableObject
{
    [ObservableProperty] private int page = 1;

    public DocumentTabViewModel(string path, PdfDocumentModel metadata, PdfSearchService text, List<AnnotationItem> annotations)
    {
        Path = path;
        Metadata = metadata;
        Text = text;
        Annotations = annotations;
        PageOrder = Enumerable.Range(1, metadata.Count).Select(n => new DocumentPageSlot(Guid.NewGuid(), this, n)).ToArray();
    }

    internal string? Password { get; init; }
    public string Path { get; }
    public string Title => System.IO.Path.GetFileName(Path);
    public PdfDocumentModel Metadata { get; }
    public int Count => PageOrder.Count;
    public OutlineEntry[] Outline => Metadata.Outline;
    public OutlineEntry[]? SmartOutline { get; set; }
    public NavigationHistory ReadingHistory { get; } = new();
    public Dictionary<int, int> Rotations { get; } = [];
    public PdfSearchService Text { get; }
    public List<AnnotationItem> Annotations { get; }
    public IEnumerable<int> Pages => Enumerable.Range(1, Count);
    public IReadOnlyList<DocumentPageSlot> PageOrder { get; private set; }
    public int PageOrderVersion { get; private set; }
    public int[]? DraftBookmarks { get; set; }
    public bool HasPageEdits => PageOrderVersion != 0;

    public DocumentPageSlot GetPage(int number) => PageOrder[number - 1];

    public int PersistedPage => GetPage(Math.Clamp(Page, 1, Count)) is { } slot && slot.Owner == this ? slot.Page : 1;

    public OrganizerPage[] ExportOrder() => PageOrder.Select((slot, i) => slot.Export(Rotations.GetValueOrDefault(i + 1))).ToArray();

    public void ApplyPageOrder(IReadOnlyList<DocumentPageSlot> order, IReadOnlyList<int> originalBookmarks)
    {
        if (order.Count == 0) throw new ArgumentException("A document needs at least one page.", nameof(order));
        var oldIndexes = PageOrder.Select((slot, i) => (slot.Id, Index: i + 1)).ToDictionary(pair => pair.Id, pair => pair.Index);
        var active = GetPage(Page).Id;
        var notes = Annotations.ToLookup(note => note.Page);
        var bookmarks = (DraftBookmarks ?? originalBookmarks).ToHashSet();
        var remapped = new List<AnnotationItem>();
        var marks = new List<int>();
        var displayed = 0;
        for (var i = 0; i < order.Count; i++)
        {
            var slot = order[i];
            if (slot.Id == active) displayed = i + 1;
            var existed = oldIndexes.TryGetValue(slot.Id, out var previous);
            if (!existed && slot.CopiedFrom is Guid original) oldIndexes.TryGetValue(original, out previous);
            if (previous == 0) continue;
            if (bookmarks.Contains(previous)) marks.Add(i + 1);
            foreach (var annotation in notes[previous])
                remapped.Add(annotation with { Page = i + 1, Id = existed ? annotation.Id : Guid.NewGuid() });
        }

        PageOrder = order.ToArray();
        PageOrderVersion++;
        Annotations.Clear();
        Annotations.AddRange(remapped);
        Rotations.Clear();
        DraftBookmarks = marks.ToArray();
        Page = displayed != 0 ? displayed : Math.Clamp(Page, 1, Count);
        ReadingHistory.Clear();
        OnPropertyChanged(nameof(Count));
    }

    public PageWord[] GetWords(int page)
    {
        var slot = GetPage(page);
        return slot.Owner.Text.GetWords(slot.Page);
    }

    public PdfInternalLink[] GetLinks(int page)
    {
        var slot = GetPage(page);
        return slot.Owner.Text.GetLinks(slot.Page)
            .Select(link => link with { Page = FindSourcePage(slot.Owner, link.Page) })
            .Where(link => link.Page > 0).ToArray();
    }

    private int FindSourcePage(DocumentTabViewModel owner, int sourcePage)
    {
        var order = PageOrder;
        for (var i = 0; i < order.Count; i++)
            if (order[i].Owner == owner && order[i].Page == sourcePage) return i + 1;
        return 0;
    }

    public OutlineEntry[] MapOutline(IEnumerable<OutlineEntry> entries)
    {
        if (!HasPageEdits) return entries.ToArray();
        return entries.Select(entry => entry with
        {
            Page = FindSourcePage(this, entry.Page),
            Children = MapOutline(entry.Children ?? [])
        }).Where(entry => entry.Page > 0 || entry.Children?.Count > 0).ToArray();
    }

    public PagePoint? ResolveOutlineAnchor(OutlineEntry entry)
    {
        var slot = GetPage(entry.Page);
        return slot.Owner.Text.ResolveOutlineAnchor(entry with { Page = slot.Page });
    }

    public IReadOnlyList<SearchMatch> Search(string query, CancellationToken token)
    {
        var order = PageOrder;
        if (!HasPageEdits) return Text.Search(query, token);
        var results = new Dictionary<DocumentTabViewModel, ILookup<int, SearchMatch>>();
        var found = new List<SearchMatch>();
        for (var i = 0; i < order.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var slot = order[i];
            if (!results.TryGetValue(slot.Owner, out var matches))
                results.Add(slot.Owner, matches = slot.Owner.Text.Search(query, token).ToLookup(match => match.Page));
            foreach (var match in matches[slot.Page]) found.Add(match with { Page = i + 1 });
        }
        return found;
    }
}

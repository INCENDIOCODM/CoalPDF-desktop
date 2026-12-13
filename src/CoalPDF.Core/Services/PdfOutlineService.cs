using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Outline;

namespace CoalPDF.Core;

public static class PdfOutlineService
{
    public static OutlineEntry[] ReadEmbedded(PdfDocument document)
    {
        if (!document.TryGetBookmarks(out var bookmarks)) return [];
        return ConvertNodes(bookmarks.Roots, document.NumberOfPages, 0).ToArray();
    }

    private static IEnumerable<OutlineEntry> ConvertNodes(IEnumerable<BookmarkNode> nodes, int pages, int depth)
    {
        foreach (var node in nodes)
        {
            var children = ConvertNodes(node.Children, pages, depth + 1).ToArray();
            if (node is DocumentBookmarkNode destination && destination.PageNumber >= 1 && destination.PageNumber <= pages)
            {
                var bounds = destination.Destination.Coordinates;
                yield return new(node.Title, destination.PageNumber, depth, bounds.Left, bounds.Top, Children: children);
            }
            else if (children.Length > 0)
                yield return new(node.Title, 0, depth, Children: children);
        }
    }

    public static OutlineEntry[] DetectHeadings(IEnumerable<(int Page, IReadOnlyList<PageWord> Words)> pages,
        CancellationToken cancellationToken = default)
    {
        var lines = new List<(int Page, PageWord[] Words, double Size, bool Bold)>();
        var bodySizes = new List<double>();
        foreach (var (page, words) in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var line in PdfTextSelectionService.GroupLines(words))
            {
                var sizes = line.Where(word => word.PointSize > 0).Select(word => word.PointSize).Order().ToArray();
                if (sizes.Length == 0) continue;
                var size = sizes[sizes.Length / 2];
                lines.Add((page, line, size, line.Count(word => word.Bold) * 2 >= line.Length));
                foreach (var word in line)
                    if (word.PointSize > 0) bodySizes.AddRange(Enumerable.Repeat(word.PointSize, Math.Min(20, word.Text.Length)));
            }
        }

        if (bodySizes.Count == 0) return [];
        bodySizes.Sort();
        var body = bodySizes[bodySizes.Count / 2];
        var candidates = lines.Where(line =>
            line.Words.Length <= 16 && line.Words.Any(word => word.Text.Any(char.IsLetter)) &&
            (line.Size >= body * 1.26 || (line.Bold && line.Size >= body * .98 &&
             !line.Words[^1].Text.EndsWith('.')))).ToArray();
        if (candidates.Length == 0) return [];

        var root = new List<OutlineEntry>();
        var group = new List<OutlineEntry>();
        var max = candidates.Max(line => line.Size);
        OutlineEntry? heading = null;
        foreach (var line in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bounds = line.Words.Select(word => word.Bounds).Aggregate(PdfTextSelectionService.Union);
            var entry = new OutlineEntry(string.Join(' ', line.Words.Select(word => word.Text)), line.Page, 0,
                Anchor: new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2));
            if (heading is null || line.Size >= max * .85)
            {
                if (heading is not null) root.Add(heading with { Children = group.ToArray() });
                heading = entry;
                group.Clear();
            }
            else group.Add(entry with { Depth = 1 });
        }
        if (heading is not null) root.Add(heading with { Children = group.ToArray() });
        return root.ToArray();
    }

    internal static PagePoint? ResolveAnchor(Page page, double? left, double? top)
    {
        if (top is null && left is null) return null;
        var box = page.CropBox.Bounds;
        var x = left is double horizontal ? (horizontal - box.Left) / Math.Max(1, box.Width) : .5;
        var y = top is double fromBottom ? (box.Top - fromBottom) / Math.Max(1, box.Height) : .15;
        return PageRotation.Transform(new((float)Math.Clamp(x, 0, 1), (float)Math.Clamp(y, 0, 1)), page.Rotation.Value);
    }

    internal static PdfInternalLink[] ReadLinks(PdfDocument document, Page page)
    {
        var anchors = new Dictionary<int, Page>();
        var links = new List<PdfInternalLink>();
        foreach (var annotation in page.GetAnnotations())
        {
            if (annotation.Action is not GoToAction action) continue;
            var target = action.Destination;
            if (target.PageNumber < 1 || target.PageNumber > document.NumberOfPages) continue;
            var coordinates = target.Coordinates;
            PagePoint? anchor = null;
            if (coordinates.Left.HasValue || coordinates.Top.HasValue)
            {
                if (!anchors.TryGetValue(target.PageNumber, out var destination))
                    anchors.Add(target.PageNumber, destination = document.GetPage(target.PageNumber));
                anchor = ResolveAnchor(destination, coordinates.Left, coordinates.Top);
            }
            var rect = annotation.Rectangle;
            links.Add(new(new((float)(rect.Left / page.Width), (float)(1 - rect.Top / page.Height),
                (float)(rect.Width / page.Width), (float)(rect.Height / page.Height)), target.PageNumber, anchor));
        }
        return links.ToArray();
    }
}

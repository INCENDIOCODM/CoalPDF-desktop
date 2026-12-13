namespace CoalPDF.Core;

public sealed record TextSelection(string Text, IReadOnlyList<PageRect> Bands);

public static class PdfTextSelectionService
{
    public static PageWord[] InReadingOrder(IEnumerable<PageWord> words) =>
        GroupLines(words).SelectMany(line => line).ToArray();

    public static TextSelection Create(IEnumerable<PageWord> words)
    {
        var lines = GroupLines(words);
        var text = new System.Text.StringBuilder();
        var bands = new List<PageRect>();
        PageRect? previous = null;
        foreach (var line in lines)
        {
            var lineBounds = line.Select(word => word.Bounds).Aggregate(Union);
            if (previous is { } last)
                text.Append(lineBounds.Y - last.Bottom > Math.Max(last.Height, lineBounds.Height) * 1.1f ? "\n\n" : "\n");
            text.AppendJoin(' ', line.Select(word => word.Text));
            previous = lineBounds;

            var run = line[0].Bounds;
            foreach (var word in line.Skip(1))
            {
                var rect = word.Bounds;
                if (rect.X - run.Right > Math.Max(.025f, lineBounds.Height * 2.8f))
                {
                    bands.Add(run);
                    run = rect;
                }
                else run = Union(run, rect);
            }
            bands.Add(run);
        }
        return new(text.ToString(), bands);
    }

    public static IReadOnlyList<PageWord[]> GroupLines(IEnumerable<PageWord> words)
    {
        var lines = new List<Line>();
        foreach (var word in words.Where(word => !string.IsNullOrWhiteSpace(word.Text))
                     .OrderBy(word => word.Baseline ?? word.Bounds.Bottom).ThenBy(word => word.Bounds.X))
        {
            var baseline = word.Baseline ?? word.Bounds.Bottom;
            var height = word.Bounds.Height;
            var line = lines.Count > 0 ? lines[^1] : null;
            if (line is null || Math.Abs(line.Baseline - baseline) >= Math.Max(.001f, Math.Max(height, line.Height) * .45f))
                lines.Add(line = new Line(baseline, height));
            line.Words.Add(word with { Text = string.Join(' ', word.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) });
        }
        return lines.Select(line => line.Words.OrderBy(word => word.Bounds.X).ToArray()).ToArray();
    }

    public static PageRect Union(PageRect a, PageRect b)
    {
        var x = Math.Min(a.X, b.X);
        var y = Math.Min(a.Y, b.Y);
        return new(x, y, Math.Max(a.Right, b.Right) - x, Math.Max(a.Bottom, b.Bottom) - y);
    }

    private sealed record Line(float Baseline, float Height)
    {
        public List<PageWord> Words { get; } = [];
    }
}

namespace CoalPDF.Core;

public readonly record struct PagePoint(float X, float Y);
public readonly record struct PageRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;

    public float DistanceSquared(PagePoint point)
    {
        var dx = Math.Max(0, Math.Max(X - point.X, point.X - X - Width));
        var dy = Math.Max(0, Math.Max(Y - point.Y, point.Y - Y - Height));
        return dx * dx + dy * dy;
    }
}

public sealed record PageWord(string Text, PageRect Bounds, float? Baseline = null, double PointSize = 0, bool Bold = false);
public sealed record OutlineEntry(string Title, int Page, int Depth, double? Left = null, double? Top = null, PagePoint? Anchor = null, IReadOnlyList<OutlineEntry>? Children = null)
{
    public string Display => new string(' ', Depth * 3) + Title;
}

public sealed record SearchMatch(int Page, string Excerpt, IReadOnlyList<PageRect> Bounds)
{
    public string Display => $"Page {Page} · {Excerpt}";
}

public sealed record PdfInternalLink(PageRect Bounds, int Page, PagePoint? Anchor);

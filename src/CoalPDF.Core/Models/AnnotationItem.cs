namespace CoalPDF.Core;

public enum AnnotationKind { Pen, Marker, Highlight, Note, TextBox, Rectangle, Ellipse, Underline, Strikethrough, Arrow, Stamp }

public sealed record AnnotationStyle(string? Color = null, float Width = 3, float Opacity = 1)
{
    public static AnnotationStyle Default { get; } = new();
}

public sealed record AnnotationItem(int Page, AnnotationKind Kind)
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public PagePoint[] Points { get; init; } = [];
    public PageRect[] Rectangles { get; init; } = [];
    public string? Text { get; init; }
    public AnnotationStyle? Style { get; init; }

    public bool Hits(PagePoint point, float tolerance)
    {
        if (Rectangles.Any(rect => rect.DistanceSquared(point) <= tolerance * tolerance)) return true;
        for (var i = 0; i < Points.Length; i++)
        {
            var a = Points[i];
            var b = Points[Math.Min(i + 1, Points.Length - 1)];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var t = Math.Clamp(((point.X - a.X) * dx + (point.Y - a.Y) * dy) /
                Math.Max(dx * dx + dy * dy, .000001f), 0, 1);
            var x = a.X + t * dx - point.X;
            var y = a.Y + t * dy - point.Y;
            if (x * x + y * y <= tolerance * tolerance) return true;
        }
        return false;
    }
}

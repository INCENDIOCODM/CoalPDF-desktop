using SkiaSharp;

namespace CoalPDF.Core;

public static class AnnotationDrawing
{
    public static void Draw(SKCanvas canvas, SKRect page, IEnumerable<AnnotationItem> annotations, bool showNoteText = false, SKTypeface? typeface = null)
    {
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        foreach (var annotation in annotations)
        {
            paint.Style = SKPaintStyle.Fill;
            if (annotation.Kind is AnnotationKind.Highlight or AnnotationKind.Underline or AnnotationKind.Strikethrough)
            {
                paint.Color = InkColor(annotation, new SKColor(255, 200, 70, 110));
                foreach (var rect in annotation.Rectangles)
                {
                    var box = Map(rect, page);
                    if (annotation.Kind == AnnotationKind.Highlight) canvas.DrawRect(box, paint);
                    else
                    {
                        var y = annotation.Kind == AnnotationKind.Underline ? box.Bottom : box.MidY;
                        paint.StrokeWidth = StrokeWidth(annotation, page, .002f);
                        canvas.DrawLine(box.Left, y, box.Right, y, paint);
                    }
                }
            }
            else if (annotation.Kind == AnnotationKind.Note && annotation.Points.Length > 0)
            {
                DrawNote(canvas, page, annotation, paint, showNoteText, typeface);
            }
            else if (annotation.Kind is AnnotationKind.Rectangle or AnnotationKind.Ellipse)
            {
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = InkColor(annotation, new SKColor(38, 151, 159));
                paint.StrokeWidth = StrokeWidth(annotation, page, .004f);
                foreach (var rect in annotation.Rectangles)
                {
                    if (annotation.Kind == AnnotationKind.Ellipse) canvas.DrawOval(Map(rect, page), paint);
                    else canvas.DrawRect(Map(rect, page), paint);
                }
            }
            else if (annotation.Kind == AnnotationKind.Stamp && annotation.Points.Length > 0)
            {
                var position = Map(annotation.Points[0], page);
                var size = Math.Max(8, page.Width * .026f);
                using var font = new SKFont(typeface ?? SKTypeface.Default, size);
                var label = annotation.Text ?? "REVIEW";
                var box = SKRect.Create(position.X, position.Y, font.MeasureText(label) + size, size * 1.65f);
                paint.Color = new SKColor(27, 54, 59, 235);
                canvas.DrawRoundRect(box, 3, 3, paint);
                paint.Color = InkColor(annotation, new SKColor(98, 207, 213));
                canvas.DrawText(label, position.X + size / 2, position.Y + size * 1.17f, SKTextAlign.Left, font, paint);
            }
            else if (annotation.Kind == AnnotationKind.Arrow && annotation.Points.Length > 1)
            {
                var start = Map(annotation.Points[0], page);
                var end = Map(annotation.Points[^1], page);
                var angle = MathF.Atan2(end.Y - start.Y, end.X - start.X);
                var size = Math.Max(6, page.Width * .022f);
                paint.StrokeWidth = StrokeWidth(annotation, page, .004f);
                paint.Color = InkColor(annotation, new SKColor(54, 181, 189));
                canvas.DrawLine(start, end, paint);
                foreach (var side in new[] { -.55f, .55f })
                    canvas.DrawLine(end, new SKPoint(end.X - size * MathF.Cos(angle + side),
                        end.Y - size * MathF.Sin(angle + side)), paint);
            }
            else if (annotation.Kind == AnnotationKind.TextBox && annotation.Points.Length > 0)
            {
                DrawTextBox(canvas, page, annotation, paint, Map(annotation.Points[0], page), new SKColor(38, 151, 159), typeface);
            }
            else if (annotation.Points.Length > 0)
            {
                paint.Color = InkColor(annotation, annotation.Kind == AnnotationKind.Pen ? new SKColor(38, 151, 159) : new SKColor(255, 203, 72, 105));
                paint.StrokeWidth = StrokeWidth(annotation, page, annotation.Kind == AnnotationKind.Pen ? .004f : .018f);
                if (annotation.Points.Length == 1)
                {
                    canvas.DrawCircle(Map(annotation.Points[0], page), paint.StrokeWidth / 2, paint);
                    continue;
                }
                paint.Style = SKPaintStyle.Stroke;
                using var path = new SKPath();
                path.MoveTo(Map(annotation.Points[0], page));
                foreach (var point in annotation.Points.AsSpan(1)) path.LineTo(Map(point, page));
                canvas.DrawPath(path, paint);
            }
        }
    }

    private static SKColor InkColor(AnnotationItem annotation, SKColor fallback)
    {
        var style = annotation.Style;
        var color = style?.Color is { } hex && SKColor.TryParse(hex, out var custom) ? custom : fallback;
        var baseAlpha = fallback.Alpha;
        return color.WithAlpha((byte)(baseAlpha * Math.Clamp(style?.Opacity ?? 1, 0, 1)));
    }

    private static float StrokeWidth(AnnotationItem annotation, SKRect page, float scale) =>
        Math.Max(1, page.Width * scale * Math.Clamp((annotation.Style?.Width ?? 3) / 3, .3f, 6));

    private static void DrawTextBox(SKCanvas canvas, SKRect page, AnnotationItem annotation, SKPaint paint, SKPoint location, SKColor accent, SKTypeface? typeface)
    {
        if (string.IsNullOrWhiteSpace(annotation.Text)) return;
        var width = page.Width * .32f;
        var padding = page.Width * .014f;
        using var font = new SKFont(typeface ?? SKTypeface.Default, Math.Max(6, page.Width * .023f));
        var lines = Wrap(annotation.Text, font, width - padding * 2);
        var height = Math.Min(page.Height, lines.Count * font.Spacing + padding * 2);
        var left = Math.Clamp(location.X, page.Left, page.Right - width);
        var top = Math.Clamp(location.Y, page.Top, page.Bottom - height);
        var rect = SKRect.Create(left, top, width, height);
        canvas.Save();
        canvas.ClipRect(rect);
        paint.Color = new SKColor(28, 32, 38, 235);
        canvas.DrawRect(rect, paint);
        paint.Color = InkColor(annotation, accent);
        canvas.DrawRect(SKRect.Create(left, top, Math.Max(1, padding / 3), height), paint);
        paint.Color = SKColors.White;
        for (var i = 0; i < lines.Count; i++)
            canvas.DrawText(lines[i], left + padding, top + padding + font.Size + i * font.Spacing,
                SKTextAlign.Left, font, paint);
        canvas.Restore();
    }

    private static void DrawNote(SKCanvas canvas, SKRect page, AnnotationItem annotation, SKPaint paint, bool showText, SKTypeface? typeface)
    {
        var location = Map(annotation.Points[0], page);
        var size = Math.Max(10, page.Width * .025f);
        var marker = SKRect.Create(location.X - size / 2, location.Y - size / 2, size, size);
        paint.Color = new SKColor(251, 191, 95);
        canvas.DrawRoundRect(marker, 3, 3, paint);
        paint.Color = new SKColor(67, 43, 21);
        using var font = new SKFont(typeface ?? SKTypeface.Default, size * .65f);
        canvas.DrawText("•", location.X, location.Y + font.Size / 3, SKTextAlign.Center, font, paint);
        if (!showText || string.IsNullOrWhiteSpace(annotation.Text)) return;

        var padding = size * .4f;
        var width = page.Width * .38f;
        var textWidth = width - padding * 2;
        var lines = Wrap(annotation.Text, font, textWidth);
        var maxHeight = page.Height - padding * 2;
        if (lines.Count * font.Spacing > maxHeight)
        {
            font.Size *= maxHeight / (lines.Count * font.Spacing);
            lines = Wrap(annotation.Text, font, textWidth);
        }

        var height = Math.Min(page.Height, lines.Count * font.Spacing + padding * 2);
        var x = Math.Clamp(marker.Right + padding, page.Left, page.Right - width);
        var y = Math.Clamp(marker.Top, page.Top, page.Bottom - height);
        paint.Color = new SKColor(255, 229, 163);
        canvas.DrawRoundRect(SKRect.Create(x, y, width, height), padding, padding, paint);
        paint.Color = new SKColor(67, 43, 21);
        for (var i = 0; i < lines.Count; i++)
            canvas.DrawText(lines[i], x + padding, y + padding + font.Size + i * font.Spacing,
                SKTextAlign.Left, font, paint);
    }

    private static List<string> Wrap(string text, SKFont font, float width)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = line.Length == 0 ? word : $"{line} {word}";
                if (line.Length > 0 && font.MeasureText(candidate) > width)
                {
                    lines.Add(line);
                    line = word;
                }
                else line = candidate;
            }
            lines.Add(line);
        }
        return lines;
    }

    public static SKRect Map(PageRect rect, SKRect page) => SKRect.Create(
        page.Left + rect.X * page.Width, page.Top + rect.Y * page.Height,
        rect.Width * page.Width, rect.Height * page.Height);

    private static SKPoint Map(PagePoint point, SKRect page) =>
        new(page.Left + point.X * page.Width, page.Top + point.Y * page.Height);
}

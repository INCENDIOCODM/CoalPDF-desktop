using SkiaSharp;

namespace CoalPDF.Core;

public static class PageContentBounds
{
    public static PageRect Full { get; } = new(0, 0, 1, 1);

    public static PageRect Find(SKImage image)
    {
        const int size = 240;
        using var bitmap = new SKBitmap(size, size);
        using (var canvas = new SKCanvas(bitmap))
            canvas.DrawImage(image, SKRect.Create(size, size), new SKSamplingOptions(SKFilterMode.Linear));
        var pixels = bitmap.Pixels;
        int left = size, top = size, right = -1, bottom = -1;
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var pixel = pixels[y * size + x];
            if (pixel.Red >= 235 && pixel.Green >= 235 && pixel.Blue >= 235) continue;
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }
        if (right < left || bottom < top) return Full;
        const int padding = 7;
        left = Math.Max(0, left - padding);
        top = Math.Max(0, top - padding);
        right = Math.Min(size, right + padding + 1);
        bottom = Math.Min(size, bottom + padding + 1);
        // Retain at least a quarter-page in each dimension for pages with sparse marks.
        if (right - left < size / 4) { left = 0; right = size; }
        if (bottom - top < size / 4) { top = 0; bottom = size; }
        return new(left / (float)size, top / (float)size, (right - left) / (float)size, (bottom - top) / (float)size);
    }
}

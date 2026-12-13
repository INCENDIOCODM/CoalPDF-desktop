using PDFtoImage;
using SkiaSharp;

namespace CoalPDF.Core;

public sealed class PdfRenderService : IPdfRenderService
{
    public const int PreviewDpi = 108;
    private const long PreviewBudget = 96 * 1024 * 1024;
    private readonly object cacheLock = new();
    private readonly LinkedList<(PreviewKey Key, PageTexture Texture, long Bytes)> previewOrder = new();
    private readonly Dictionary<PreviewKey, LinkedListNode<(PreviewKey Key, PageTexture Texture, long Bytes)>> previews = new();
    private long previewBytes;

    public sealed record PageTexture(SKImage Image, PageRect Content);
    private sealed record PreviewKey(string Path, int Page, long FileLength, DateTime Modified, string? Password);

    public PageTexture RenderPreview(string path, int page, string? password = null)
    {
        var file = new FileInfo(path);
        var key = new PreviewKey(path, page, file.Length, file.LastWriteTimeUtc, password);
        lock (cacheLock)
        {
            if (previews.TryGetValue(key, out var cached))
            {
                previewOrder.Remove(cached);
                previewOrder.AddLast(cached);
                return cached.Value.Texture;
            }
        }

        var image = Render(path, page, PreviewDpi, password);
        PageTexture texture;
        try { texture = new(image, PageContentBounds.Find(image)); }
        catch { image.Dispose(); throw; }
        var bytes = (long)image.Width * image.Height * 4;
        lock (cacheLock)
        {
            if (previews.TryGetValue(key, out var cached))
            {
                image.Dispose();
                return cached.Value.Texture;
            }

            if (bytes > PreviewBudget) return texture;
            previews[key] = previewOrder.AddLast((key, texture, bytes));
            previewBytes += bytes;
            while (previewBytes > PreviewBudget && previewOrder.First is { } first)
            {
                previewOrder.RemoveFirst();
                previews.Remove(first.Value.Key);
                previewBytes -= first.Value.Bytes;
                // The canvas and render thread may still hold an evicted image.
            }
        }
        return texture;
    }

    public static int DetailDpi(double visualScale, double renderScaling)
    {
        const int baseDpi = 96;
        const int dpiStep = 12;
        var minimum = renderScaling >= 1.5 ? 2 : visualScale > 1.15 ? 1.5 : 1;
        var pixelScale = Math.Clamp(visualScale * renderScaling, minimum, 4);
        var dpi = (int)Math.Ceiling(baseDpi * pixelScale / dpiStep) * dpiStep;
        return dpi > PreviewDpi ? dpi : 0;
    }

    public SKImage Render(string path, int page, int dpi = 144, string? password = null)
    {
        if (OperatingSystem.IsLinux() || OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
        {
            using var source = File.OpenRead(path);
            using var bitmap = Conversion.ToImage(source, page: page - 1, password: password,
                options: new RenderOptions(Dpi: dpi, AntiAliasing: PdfAntiAliasing.All, BackgroundColor: SKColors.White));
            if (bitmap.ColorType is SKColorType.Bgra8888 or SKColorType.Rgba8888 &&
                bitmap.AlphaType is SKAlphaType.Premul or SKAlphaType.Opaque)
            {
                bitmap.SetImmutable();
                return SKImage.FromBitmap(bitmap);
            }

            using var premultiplied = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using (var canvas = new SKCanvas(premultiplied))
            using (var paint = new SKPaint { BlendMode = SKBlendMode.Src })
                canvas.DrawBitmap(bitmap, 0, 0, paint);
            premultiplied.SetImmutable();
            return SKImage.FromBitmap(premultiplied);
        }
        throw new PlatformNotSupportedException("PDF rendering requires Linux, Windows, or macOS.");
    }

    public void ExportFlattened(string source, string destination, int count, IReadOnlyList<AnnotationItem> annotations,
        IReadOnlyDictionary<int, int>? rotations = null, SKTypeface? annotationTypeface = null, string? password = null)
        => ExportFlattened(destination, Enumerable.Range(1, count)
            .Select(page => new OrganizerPage(source, page, rotations?.GetValueOrDefault(page) ?? 0, password))
            .ToArray(), annotations, annotationTypeface);

    public void ExportFlattened(string destination, IReadOnlyList<OrganizerPage> pages,
        IReadOnlyList<AnnotationItem> annotations, SKTypeface? annotationTypeface = null)
    {
        var target = Path.GetFullPath(destination);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (pages.Any(page => string.Equals(Path.GetFullPath(page.Source), target, comparison)))
            throw new IOException("Choose a different file for the flattened copy.");

        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".coalpdf-{Guid.NewGuid():N}.tmp");
        var byPage = annotations.ToLookup(annotation => annotation.Page);
        const int dpi = 144;
        try
        {
            using (var output = File.Create(temporary))
            using (var pdf = SKDocument.CreatePdf(output))
            {
                for (var page = 1; page <= pages.Count; page++)
                {
                    var input = pages[page - 1];
                    using var image = Render(input.Source, input.Number, dpi, input.Password);
                    var rect = SKRect.Create(image.Width * 72f / dpi, image.Height * 72f / dpi);
                    var rotation = input.Rotation;
                    var swapped = PageRotation.SwapsAxes(rotation);
                    var canvas = pdf.BeginPage(swapped ? rect.Height : rect.Width, swapped ? rect.Width : rect.Height);
                    canvas.Translate(swapped ? rect.MidY : rect.MidX, swapped ? rect.MidX : rect.MidY);
                    canvas.RotateDegrees(rotation);
                    canvas.Translate(-rect.MidX, -rect.MidY);
                    canvas.DrawImage(image, rect);
                    AnnotationDrawing.Draw(canvas, rect, byPage[page], showNoteText: true, typeface: annotationTypeface);
                    pdf.EndPage();
                }
                pdf.Close();
            }
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}

using SkiaSharp;

namespace CoalPDF.Core;

public interface IPdfRenderService
{
    SKImage Render(string path, int page, int dpi = 144, string? password = null);
}

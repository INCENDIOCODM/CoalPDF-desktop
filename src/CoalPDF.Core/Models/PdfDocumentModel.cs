namespace CoalPDF.Core;

public sealed record PdfDocumentModel(int Count, OutlineEntry[] Outline, double Version, long FileSize,
    string? Title = null, string? Author = null, string? Subject = null, string? Producer = null, bool Encrypted = false);

public static class PageRotation
{
    public static int Normalize(int degrees) => ((degrees % 360) + 360) % 360;
    public static bool SwapsAxes(int degrees) => Normalize(degrees) is 90 or 270;

    public static PagePoint Transform(PagePoint point, int degrees) => Normalize(degrees) switch
    {
        90 => new(1 - point.Y, point.X),
        180 => new(1 - point.X, 1 - point.Y),
        270 => new(point.Y, 1 - point.X),
        _ => point
    };
}

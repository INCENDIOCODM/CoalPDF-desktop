namespace CoalPDF.Core;

public sealed record PdfPageStatistics(double Width, double Height, int Words);

public sealed record PdfReadingStatistics(IReadOnlyDictionary<int, PdfPageStatistics> Pages, int EmbeddedFonts);

using System.Collections.Concurrent;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Tokens;

namespace CoalPDF.Core;

public sealed class PdfSearchService(string path, string? password = null)
{
    private readonly ConcurrentDictionary<int, PageWord[]> pages = new();
    private readonly ConcurrentDictionary<int, PdfInternalLink[]> links = new();

    public PdfDocumentModel Inspect()
    {
        using var document = OpenDocument();
        return new(document.NumberOfPages, PdfOutlineService.ReadEmbedded(document), document.Version, new FileInfo(path).Length, document.Information.Title, document.Information.Author,
            document.Information.Subject, document.Information.Producer, document.IsEncrypted);
    }

    private PdfDocument OpenDocument() => PdfDocument.Open(path, new ParsingOptions { Password = password ?? "" });

    public string InspectFonts(CancellationToken cancellationToken)
    {
        using var document = OpenDocument();
        var fonts = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in document.GetPages())
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var letter in page.Letters)
                if (!string.IsNullOrWhiteSpace(letter.FontName)) fonts.Add(letter.FontName);
        }
        return fonts.Count == 0 ? "No fonts found in the text layer." : string.Join(Environment.NewLine, fonts);
    }

    public PdfReadingStatistics ReadStatistics(IEnumerable<int> pageNumbers, CancellationToken cancellationToken)
    {
        using var document = OpenDocument();
        var metrics = new Dictionary<int, PdfPageStatistics>();
        foreach (var number in pageNumbers.Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = document.GetPage(number);
            var words = pages.GetOrAdd(number, _ => ReadWords(page));
            metrics.Add(number, new(page.Width, page.Height, words.Length));
        }

        // A descriptor may be shared by multiple font dictionaries. Count the
        // actual embedded font programs once, including Type 0 descendants.
        var programs = new HashSet<IToken>();
        NameToken[] fontFiles = [NameToken.Create("FontFile"), NameToken.Create("FontFile2"), NameToken.Create("FontFile3")];
        foreach (var reference in document.Structure.CrossReferenceTable.ObjectOffsets.Keys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (document.Structure.GetObject(reference)?.Data is not DictionaryToken descriptor) continue;
            foreach (var fontFile in fontFiles)
                if (descriptor.TryGet(fontFile, out var program)) programs.Add(program);
        }
        return new(metrics, programs.Count);
    }

    public PagePoint? ResolveOutlineAnchor(OutlineEntry entry)
    {
        if (entry.Anchor.HasValue || (entry.Top is null && entry.Left is null)) return entry.Anchor;
        using var document = OpenDocument();
        return PdfOutlineService.ResolveAnchor(document.GetPage(entry.Page), entry.Left, entry.Top);
    }

    public OutlineEntry[] BuildSmartOutline(CancellationToken cancellationToken)
    {
        using var document = OpenDocument();
        IEnumerable<(int Page, IReadOnlyList<PageWord> Words)> ReadPages()
        {
            for (var page = 1; page <= document.NumberOfPages; page++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return (page, pages.GetOrAdd(page, number => ReadWords(document, number)));
            }
        }
        return PdfOutlineService.DetectHeadings(ReadPages(), cancellationToken);
    }

    public PdfInternalLink[] GetLinks(int page) => links.GetOrAdd(page, number =>
    {
        using var document = OpenDocument();
        return PdfOutlineService.ReadLinks(document, document.GetPage(number));
    });

    public PageWord[] GetWords(int page) => pages.GetOrAdd(page, number =>
    {
        using var document = OpenDocument();
        return ReadWords(document, number);
    });

    public IReadOnlyList<SearchMatch> Search(string query, CancellationToken cancellationToken)
    {
        query = string.Join(' ', query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var matches = new List<SearchMatch>();
        if (query.Length == 0) return matches;

        using var document = OpenDocument();
        for (var page = 1; page <= document.NumberOfPages; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var words = pages.GetOrAdd(page, number => ReadWords(document, number));
            var text = string.Join(' ', words.Select(word => word.Text));
            var starts = new int[words.Length];
            for (var i = 1; i < words.Length; i++)
                starts[i] = starts[i - 1] + words[i - 1].Text.Length + 1;
            for (var position = 0; position < text.Length;)
            {
                var match = text.IndexOf(query, position, StringComparison.OrdinalIgnoreCase);
                if (match < 0) break;
                position = match + query.Length;
                var first = WordAt(starts, match);
                var last = WordAt(starts, position - 1);
                var from = Math.Max(0, match - 28);
                var to = Math.Min(text.Length, position + 36);
                matches.Add(new(page, text[from..to], words[first..(last + 1)].Select(w => w.Bounds).ToArray()));
            }
        }
        return matches;
    }

    private static int WordAt(int[] starts, int position)
    {
        var index = Array.BinarySearch(starts, position);
        return index >= 0 ? index : Math.Max(0, ~index - 1);
    }

    private static PageWord[] ReadWords(PdfDocument document, int number) => ReadWords(document.GetPage(number));

    private static PageWord[] ReadWords(Page page) =>
        PdfTextSelectionService.InReadingOrder(page.GetWords().SelectMany(word => SplitWord(word, page)));

    private static IEnumerable<PageWord> SplitWord(Word word, Page page)
    {
        if (word.Letters.Count == 0) yield break;
        var letters = new List<Letter>();
        foreach (var letter in word.Letters)
        {
            var whitespace = string.IsNullOrWhiteSpace(letter.Value);
            var gap = letters.Count > 0 &&
                Math.Abs(letter.StartBaseLine.Y - letters[^1].StartBaseLine.Y) < letter.PointSize * .3 &&
                letter.StartBaseLine.X - letters[^1].EndBaseLine.X > Math.Max(.6, letter.PointSize * .23);
            if ((whitespace || gap) && letters.Count > 0)
            {
                yield return MakeWord(letters, page);
                letters.Clear();
            }
            if (!whitespace) letters.Add(letter);
        }
        if (letters.Count > 0) yield return MakeWord(letters, page);
    }

    private static PageWord MakeWord(List<Letter> letters, Page page)
    {
        var x = letters.Min(letter => letter.BoundingBox.Left);
        var y = letters.Max(letter => letter.BoundingBox.Top);
        var right = letters.Max(letter => letter.BoundingBox.Right);
        var bottom = letters.Min(letter => letter.BoundingBox.Bottom);
        return new(string.Concat(letters.Select(letter => letter.Value)), new((float)(x / page.Width),
            (float)(1 - y / page.Height), (float)((right - x) / page.Width), (float)((y - bottom) / page.Height)),
            (float)(1 - letters[0].StartBaseLine.Y / page.Height), letters.Max(letter => letter.PointSize),
            letters.Any(letter => letter.FontName?.Contains("Bold", StringComparison.OrdinalIgnoreCase) == true ||
                                  letter.FontName?.Contains("Black", StringComparison.OrdinalIgnoreCase) == true));
    }
}

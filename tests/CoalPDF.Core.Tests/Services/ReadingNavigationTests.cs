using System.Globalization;
using System.Text;
using Xunit;

namespace CoalPDF.Core.Tests;

public sealed class ReadingNavigationTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("coalpdf-reading-").FullName;

    [Fact]
    public void SelectionPreservesSpacesAndMergesOnlyContiguousRuns()
    {
        var words = new[]
        {
            Word("assumptions", .21f, .24f, .1f, 12),
            Word("starts", .32f, .20f, .06f, 12),
            Word("Deduction", .21f, .20f, .1f, 12),
            Word("column", .73f, .20f, .07f, 12),
            Word("next", .21f, .34f, .07f, 12)
        };

        var selection = PdfTextSelectionService.Create(words);
        Assert.Equal("Deduction starts column\nassumptions\n\nnext", selection.Text);
        Assert.Equal(4, selection.Bands.Count);
        Assert.Equal(.21f, selection.Bands[0].X, 4);
        Assert.Equal(.38f, selection.Bands[0].Right, 4);
    }

    [Fact]
    public void StudyDeckRecoversHighlightsAndQuotesCsvNotes()
    {
        AnnotationItem[] notes =
        [
            new(3, AnnotationKind.Note) { Text = "=Say \"hello\", then pause." },
            new(1, AnnotationKind.Highlight) { Rectangles = [new(.1f, .2f, .32f, .02f)] },
            new(3, AnnotationKind.Pen)
        ];
        PageWord[] Words(int page) => page == 1
            ? [Word("Natural", .12f, .20f, .12f, 12), Word("selection", .25f, .20f, .14f, 12)]
            : [];

        var markdown = StudyNotesExporter.CreateDeck(notes, Words, csv: false);
        Assert.Contains("**A:** Natural selection", markdown);
        Assert.Contains("**Q:** What does note 1 on page 3 explain?", markdown);
        var csv = StudyNotesExporter.CreateDeck(notes, Words, csv: true);
        Assert.Equal(
            "Page,Question,Answer\r\n" +
            "1,\"What is the marked passage 1 on page 1?\",\"Natural selection\"\r\n" +
            "3,\"What does note 1 on page 3 explain?\",\"'=Say \"\"hello\"\", then pause.\"\r\n",
            csv);
    }

    [Fact]
    public void SmartOutlineFindsTypographyAndKeepsHeadingPositions()
    {
        var body = Enumerable.Range(0, 8).Select(i => Word("ordinary", .1f + i * .09f, .43f, .06f, 12));
        var headings = PdfOutlineService.DetectHeadings([(1,
            [
                Word("Section", .1f, .26f, .1f, 17, bold: true),
                Word("Chapter", .1f, .10f, .17f, 25),
                Word("One", .28f, .10f, .065f, 25), .. body
            ])]);

        var chapter = Assert.Single(headings);
        Assert.Equal("Chapter One", chapter.Title);
        Assert.InRange(chapter.Anchor!.Value.Y, .10f, .13f);
        var section = Assert.Single(chapter.Children!);
        Assert.Equal("Section", section.Title);
        Assert.Equal(1, section.Depth);
        Assert.Empty(PdfOutlineService.DetectHeadings([(2, body.ToArray())]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DirectAndNamedDestinationsResolveForOutlineAndInternalLinks(bool nameTree)
    {
        var file = Path.Combine(directory, "links.pdf");
        var destinations = nameTree
            ? "/Names << /Dests << /Names [(Second) [5 0 R /XYZ 25 390 null]] >> >>"
            : "/Dests << /Second [5 0 R /XYZ 25 390 null] >>";
        var name = nameTree ? "(Second)" : "/Second";
        WritePdf(file,
        [
            $"<< /Type /Catalog /Pages 2 0 R /Outlines 7 0 R {destinations} >>",
            "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 500] /Contents 4 0 R /Annots [10 0 R] /Resources << /Font << /F1 11 0 R >> >> >>",
            Stream("BT /F1 12 Tf 20 410 Td (Deduction starts from assumptions) Tj ET"),
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 500] /Contents 6 0 R /Resources << /Font << /F1 11 0 R >> >> >>",
            Stream("BT /F1 24 Tf 25 390 Td (Second section) Tj ET"),
            "<< /Type /Outlines /First 8 0 R /Last 8 0 R /Count 2 >>",
            "<< /Title (Direct) /Parent 7 0 R /First 9 0 R /Last 9 0 R /Count 1 /Dest [3 0 R /XYZ 20 415 null] >>",
            $"<< /Title (Named) /Parent 8 0 R /Dest {name} >>",
            $"<< /Type /Annot /Subtype /Link /Rect [20 403 200 430] /Dest {name} >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"
        ]);
        var search = new PdfSearchService(file);
        var direct = Assert.Single(search.Inspect().Outline);
        Assert.Equal(1, direct.Page);
        Assert.Equal(.17f, search.ResolveOutlineAnchor(direct)!.Value.Y, 4);
        var named = Assert.Single(direct.Children!);
        Assert.Equal(2, named.Page);
        Assert.Equal(.22f, search.ResolveOutlineAnchor(named)!.Value.Y, 4);
        var link = Assert.Single(search.GetLinks(1));
        Assert.Equal(2, link.Page);
        Assert.Equal(.22f, link.Anchor!.Value.Y, 4);
        Assert.Equal("Deduction starts from assumptions", PdfTextSelectionService.Create(search.GetWords(1)).Text);
    }

    [Fact]
    public void HistoryRestoresBothAxesAndDiscardsForwardOnNewJump()
    {
        var history = new NavigationHistory();
        var first = new ReadingPosition(3, 21.5, 417.875, 18);
        var second = new ReadingPosition(6, 8.5, 840.125, 40);
        var third = new ReadingPosition(9, 4, 1402);
        history.Record(first);
        history.Record(second);
        Assert.Equal(second, history.Back(third));
        Assert.Equal(first, history.Back(second));
        Assert.Equal(second, history.Forward(first));
        history.Record(second);
        Assert.Null(history.Forward(third));
        Assert.Equal(second, history.Back(third));
    }

    [Fact]
    public void ReorderAndRangeSelectionUseDisplayedPageOrder()
    {
        var original = new[] { "A", "B", "C", "D" };
        var moved = PageReordering.Move(original, 0, 2);
        Assert.Equal(["B", "C", "A", "D"], moved);
        Assert.Equal(["B", "C", "A"], PageReordering.Range(moved, 2, 0));
        Assert.Equal(["A", "B", "C", "D"], original);
        Assert.Equal(original, PageReordering.Move(moved, 2, 0));
    }

    [Fact]
    public void ReadingStatisticsCountWordsAndSharedEmbeddedFontPrograms()
    {
        var file = Path.Combine(directory, "statistics.pdf");
        WritePdf(file,
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 550] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            Stream("BT /F1 12 Tf 20 410 Td (Reading progress counts words) Tj ET"),
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            "<< /Type /FontDescriptor /FontName /SharedOne /FontFile2 8 0 R >>",
            "<< /Type /FontDescriptor /FontName /SharedTwo /FontFile2 8 0 R >>",
            Stream("test font payload")
        ]);

        var result = new PdfSearchService(file).ReadStatistics([1, 1], CancellationToken.None);
        Assert.Equal(new PdfPageStatistics(400, 550, 4), Assert.Single(result.Pages).Value);
        Assert.Equal(1, result.EmbeddedFonts);
    }

    [Theory]
    [InlineData(.8, 1, 0)]
    [InlineData(1.10, 1.25, 132)]
    [InlineData(.8, 1.5, 192)]
    [InlineData(1, 2, 192)]
    [InlineData(1.16, 1, 144)]
    [InlineData(1.75, 1.25, 216)]
    [InlineData(4, 2, 384)]
    public void DetailTextureUsesSettledScreenScale(double visualScale, double displayScale, int expected) =>
        Assert.Equal(expected, PdfRenderService.DetailDpi(visualScale, displayScale));

    private static PageWord Word(string text, float x, float y, float width, double size, bool bold = false) =>
        new(text, new(x, y, width, .02f), y + .019f, size, bold);

    private static string Stream(string content) => $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}\nendstream";

    private static void WritePdf(string file, string[] objects)
    {
        var pdf = new StringBuilder("%PDF-1.5\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }

        var xref = pdf.Length;
        pdf.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n")
            .Append(xref).Append("\n%%EOF\n");
        File.WriteAllText(file, pdf.ToString(), Encoding.ASCII);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}

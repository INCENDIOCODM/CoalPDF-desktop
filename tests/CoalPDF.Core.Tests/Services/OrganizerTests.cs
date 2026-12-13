using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace CoalPDF.Core.Tests;

public sealed class OrganizerTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("coalpdf-organizer-").FullName;

    [Fact]
    public void CanExtractRotateAndDeleteFromCopiesWhilePreservingTextAndSource()
    {
        var source = Path.Combine(directory, "input.pdf");
        var extracted = Path.Combine(directory, "extract.pdf");
        var edited = Path.Combine(directory, "edited.pdf");
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var text in new[] { "First page", "Second page", "Third page" })
            builder.AddPage(200, 280).AddText(text, 14, new PdfPoint(24, 220), font);
        var original = builder.Build();
        File.WriteAllBytes(source, original);

        PdfPageOrganizer.SaveCopy(source, extracted, [2], new Dictionary<int, int> { [2] = 90 });
        PdfPageOrganizer.SaveCopy(source, edited, [1, 3], new Dictionary<int, int>());
        using var single = PdfDocument.Open(extracted);
        using var without = PdfDocument.Open(edited);
        Assert.Equal(original, File.ReadAllBytes(source));
        Assert.Equal(1, single.NumberOfPages);
        Assert.Equal(90, single.GetPage(1).Rotation.Value);
        Assert.Contains("Second", single.GetPage(1).Text);
        Assert.Equal(2, without.NumberOfPages);
        Assert.Contains("First", without.GetPage(1).Text);
        Assert.Contains("Third", without.GetPage(2).Text);
        Assert.Throws<IOException>(() => PdfPageOrganizer.SaveCopy(source, source, [1], new Dictionary<int, int>()));
    }

    [Fact]
    public void StyledAnnotationsRoundTripAndEraserHitsStrokeSegments()
    {
        var source = Path.Combine(directory, "input.pdf");
        var ink = new AnnotationItem(2, AnnotationKind.Pen)
        {
            Points = [new(.2f, .3f), new(.7f, .3f)],
            Style = new("#26979F", 5, .65f)
        };
        var shape = new AnnotationItem(2, AnnotationKind.Ellipse) { Rectangles = [new(.1f, .1f, .2f, .2f)] };
        var text = new AnnotationItem(2, AnnotationKind.TextBox) { Points = [new(.25f, .4f)], Text = "Sample" };
        AnnotationPersistenceService.Save(source, [ink, shape, text]);
        var saved = AnnotationPersistenceService.Load(source);
        Assert.Equal<AnnotationKind>([AnnotationKind.Pen, AnnotationKind.Ellipse, AnnotationKind.TextBox], saved.Select(a => a.Kind));
        Assert.Equal(ink.Style, saved[0].Style);
        Assert.True(saved[0].Hits(new(.45f, .31f), .02f));
        Assert.False(saved[0].Hits(new(.45f, .35f), .02f));
        Assert.True(saved[1].Hits(new(.3f, .15f), .02f));
        Assert.Equal("Sample", saved[2].Text);
    }

    [Fact]
    public void OrganizedCopiesCanMergeReorderAndDuplicateVectorPages()
    {
        string Create(string name, string[] labels)
        {
            var path = Path.Combine(directory, name);
            var builder = new PdfDocumentBuilder();
            var font = builder.AddStandard14Font(Standard14Font.Helvetica);
            foreach (var label in labels)
                builder.AddPage(200, 280).AddText(label, 14, new PdfPoint(24, 220), font);
            File.WriteAllBytes(path, builder.Build());
            return path;
        }
        var a = Create("left.pdf", ["One", "Two"]);
        var b = Create("right.pdf", ["Three"]);
        var output = Path.Combine(directory, "combined.pdf");
        PdfPageOrganizer.SaveCopy(output, [new(b, 1), new(a, 2, 270), new(a, 2), new(a, 1)]);
        using var merged = PdfDocument.Open(output);
        Assert.Equal(new[] { "Three", "Two", "Two", "One" }, merged.GetPages().Select(page => page.Text));
        Assert.Equal(270, merged.GetPage(2).Rotation.Value);
        Assert.Equal(0, merged.GetPage(3).Rotation.Value);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}

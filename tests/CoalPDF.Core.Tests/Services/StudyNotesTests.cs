using Xunit;

namespace CoalPDF.Core.Tests;

public sealed class StudyNotesTests
{
    [Fact]
    public void NotesAreGroupedByPageAndLegacyHighlightsRecoverTheirText()
    {
        var result = StudyNotesExporter.Create("Research [draft]", [
            new(4, AnnotationKind.Note) { Text = "Check <scope>" },
            new(2, AnnotationKind.Highlight) { Rectangles = [new(.1f, .2f, .3f, .1f)] },
            new(3, AnnotationKind.Pen)
        ], [1, 4], page => page == 2 ? [new("legacy highlight", new(.12f, .21f, .05f, .04f))] : []);

        Assert.Contains(@"Research \[draft\]", result);
        Assert.Contains("- **Highlight** — legacy highlight", result);
        Assert.Contains("Check &lt;scope&gt;", result);
        Assert.DoesNotContain("## Page 3", result);
        Assert.True(result.IndexOf("## Page 1", StringComparison.Ordinal) < result.IndexOf("## Page 4", StringComparison.Ordinal));
    }
}

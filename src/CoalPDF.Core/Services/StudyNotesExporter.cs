using System.Text;

namespace CoalPDF.Core;

public static class StudyNotesExporter
{
    public static string Create(string title, IEnumerable<AnnotationItem> annotations, IEnumerable<int> bookmarks,
        Func<int, PageWord[]> words)
    {
        var result = new StringBuilder().Append("# Study notes — ").AppendLine(Escape(title)).AppendLine();
        var notes = annotations.Where(note => note.Kind is AnnotationKind.Highlight or AnnotationKind.Note or
            AnnotationKind.TextBox or AnnotationKind.Underline or AnnotationKind.Strikethrough).ToLookup(note => note.Page);
        var marked = bookmarks.ToHashSet();
        foreach (var page in notes.Select(group => group.Key).Union(marked).Order())
        {
            result.Append("## Page ").AppendLine(page.ToString()).AppendLine();
            if (marked.Contains(page)) result.AppendLine("- Bookmark");
            foreach (var note in notes[page])
            {
                var text = Recover(note, words);

                if (!string.IsNullOrWhiteSpace(text))
                    result.Append("- **").Append(note.Kind).Append("** — ").AppendLine(Escape(text));
            }
            result.AppendLine();
        }
        return result.ToString();
    }

    public static string CreateDeck(IEnumerable<AnnotationItem> annotations, Func<int, PageWord[]> words, bool csv)
    {
        var result = new StringBuilder(csv ? "Page,Question,Answer\r\n" : "# Study deck\n\n");
        var cards = annotations.Where(note => note.Kind is AnnotationKind.Highlight or AnnotationKind.Note or
            AnnotationKind.TextBox or AnnotationKind.Underline or AnnotationKind.Strikethrough).GroupBy(note => note.Page).OrderBy(page => page.Key);
        foreach (var page in cards)
        {
            var index = 0;
            foreach (var note in page)
            {
                if (Recover(note, words) is not { Length: > 0 } answer) continue;
                index++;
                var question = note.Kind is AnnotationKind.Note or AnnotationKind.TextBox
                    ? $"What does note {index} on page {page.Key} explain?"
                    : $"What is the marked passage {index} on page {page.Key}?";
                if (csv) result.Append(page.Key).Append(',').Append(Quote(question)).Append(',').Append(Quote(answer)).Append("\r\n");
                else
                {
                    if (index == 1) result.Append("## Page ").AppendLine(page.Key.ToString()).AppendLine();
                    result.Append("**Q:** ").AppendLine(question).AppendLine()
                        .Append("**A:** ").AppendLine(Escape(answer)).AppendLine();
                }
            }
        }
        return result.ToString();
    }

    private static string? Recover(AnnotationItem note, Func<int, PageWord[]> words)
    {
        if (!string.IsNullOrWhiteSpace(note.Text)) return note.Text;
        if (note.Rectangles.Length == 0) return null;
        return PdfTextSelectionService.Create(words(note.Page).Where(word => note.Rectangles.Any(region => region.DistanceSquared(
            new(word.Bounds.X + word.Bounds.Width / 2, word.Bounds.Y + word.Bounds.Height / 2)) == 0))).Text;
    }

    private static string Quote(string value)
    {
        var trimmed = value.AsSpan().TrimStart();
        if (trimmed.Length > 0 && trimmed[0] is '=' or '+' or '-' or '@') value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static string Escape(string text) => text.ReplaceLineEndings(" ").Replace("\\", "\\\\")
        .Replace("<", "&lt;").Replace(">", "&gt;").Replace("[", "\\[").Replace("]", "\\]")
        .Replace("*", "\\*").Replace("_", "\\_").Replace("`", "\\`");
}

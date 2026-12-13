using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Writer;

namespace CoalPDF.Core;

public sealed record OrganizerPage(string Source, int Number, int Rotation = 0, string? Password = null);

public static class PdfPageOrganizer
{
    public static void SaveCopy(string source, string destination, IReadOnlyList<int> pages,
        IReadOnlyDictionary<int, int> rotations, string? password = null) =>
        SaveCopy(destination, pages.Select(page => new OrganizerPage(source, page, rotations.GetValueOrDefault(page), password)).ToArray());

    public static void SaveCopy(string destination, IReadOnlyList<OrganizerPage> pages)
    {
        if (pages.Count == 0) throw new InvalidDataException("A PDF needs at least one page.");
        var target = Path.GetFullPath(destination);
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        if (pages.Any(p => comparer.Equals(Path.GetFullPath(p.Source), target)))
            throw new IOException("Choose a different file for the edited copy.");

        var sources = new Dictionary<string, PdfDocument>(comparer);
        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".coalpdf-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = File.Create(temporary))
            {
                var writer = new PdfDocumentBuilder(output, disposeStream: false);
                foreach (var item in pages)
                {
                    if (!sources.TryGetValue(item.Source, out var source))
                        sources.Add(item.Source, source = PdfDocument.Open(item.Source, new ParsingOptions { Password = item.Password ?? "" }));
                    var page = writer.AddPage(source, item.Number);
                    if (item.Rotation != 0)
                        page.SetRotation(new PageRotationDegrees(PageRotation.Normalize(source.GetPage(item.Number).Rotation.Value + item.Rotation)));
                }
                writer.Build();
            }
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            foreach (var document in sources.Values) document.Dispose();
            File.Delete(temporary);
        }
    }
}

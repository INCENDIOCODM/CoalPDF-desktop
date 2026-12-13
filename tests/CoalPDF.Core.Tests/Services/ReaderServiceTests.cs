using CoalPDF.Core;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace CoalPDF.Core.Tests;

public sealed class ReaderServiceTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("coalpdf-test-").FullName;

    [Fact]
    public void SettingsPersistPresetsAndReopenState()
    {
        var settings = new SettingsService(directory);
        var file = Path.Combine(directory, "sample.pdf");
        var state = new ReaderSettings
        {
            Filters = new(Warmth: .53f, BlackLevel: .23f, Hue: -138),
            Presets = [.. ThemePresetService.BuiltIn, new("My filter", new(Dark: false, Brightness: .12f,
                Contrast: .1f, Warmth: .3f, InvertStrength: .45f, Grayscale: .14f, BackgroundTint: "#F2EFE9",
                ForegroundTint: "#1E1E1E", ImagePreservation: .9f, TintPaper: true, Hue: 95))],
            Session = [new(file, 7)],
            Recent = [file],
            Bookmarks = new() { [file] = [1, 7] },
            ActivePath = file,
            Continuous = true
        };
        settings.Save(state);
        var loaded = new SettingsService(directory).Load();
        Assert.Equal(state.Filters, loaded.Filters);
        Assert.Equal<ThemePreset>(state.Presets, loaded.Presets);
        Assert.Equal<SessionEntry>(state.Session, loaded.Session);
        Assert.Equal(state.Recent, loaded.Recent);
        Assert.Equal([1, 7], loaded.Bookmarks[file]);
        Assert.Equal(file, loaded.ActivePath);
        Assert.True(loaded.Continuous);
        settings.Save(loaded with { Session = [] });
        Assert.Empty(settings.Load().Session);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public void ReadsLegacySettingsAndAnnotationsAfterTheRename()
    {
        var legacy = Directory.CreateDirectory(Path.Combine(directory, "NightPDF")).FullName;
        File.WriteAllText(Path.Combine(legacy, "settings.json"),
            """{"filters":{"warmth":0.4},"presets":[{"name":"Night reading","filters":{"dark":true}}]}""");
        var settings = new SettingsService(Path.Combine(directory, "CoalPDF"), legacy);
        var loaded = settings.Load();
        Assert.Equal(.4f, loaded.Filters.Warmth);
        Assert.Equal(0, loaded.Filters.Hue);
        Assert.Equal(0, Assert.Single(loaded.Presets).Filters.Hue);
        settings.Save(loaded with { Filters = loaded.Filters with { Hue = 45 } });
        Assert.Equal(45, settings.Load().Filters.Hue);

        var pdf = Path.Combine(directory, "sample.pdf");
        var note = new AnnotationItem(2, AnnotationKind.Note) { Text = "Older annotation" };
        AnnotationPersistenceService.Save(pdf, [note]);
        File.Move(AnnotationPersistenceService.PathFor(pdf), pdf + ".nightpdf.json");
        Assert.Equal(note.Id, Assert.Single(AnnotationPersistenceService.Load(pdf)).Id);
        AnnotationPersistenceService.Save(pdf, []);
        Assert.Empty(AnnotationPersistenceService.Load(pdf));
    }

    [Fact]
    public void MissingAndMalformedSettingsUseDefaults()
    {
        var settings = new SettingsService(directory);
        Assert.Empty(settings.Load().Session);
        File.WriteAllText(Path.Combine(directory, "settings.json"), "{invalid");
        Assert.Equal(new ColorFilterSettings(), settings.Load().Filters);
    }

    [Fact]
    public void DetectsSearchMatchesRendersWithPdfiumAndExportsMarkedPages()
    {
        var path = Path.Combine(directory, "sample.pdf");
        var output = Path.Combine(directory, "export.pdf");
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(300, 400).AddText("Night reading test", 18, new PdfPoint(30, 330), font);
        builder.AddPage(300, 400).AddText("Second page", 18, new PdfPoint(30, 330), font);
        var original = builder.Build();
        File.WriteAllBytes(path, original);

        var search = new PdfSearchService(path);
        Assert.Equal(2, search.Inspect().Count);
        var match = Assert.Single(search.Search("READING  test", CancellationToken.None));
        Assert.Equal(1, match.Page);
        Assert.Equal(2, match.Bounds.Count);
        Assert.All(match.Bounds, bounds =>
        {
            Assert.InRange(bounds.X, .1f, .8f);
            Assert.InRange(bounds.Y, .1f, .3f);
        });

        var annotation = new AnnotationItem(1, AnnotationKind.Highlight) { Rectangles = match.Bounds.ToArray() };
        AnnotationPersistenceService.Save(path, [annotation]);
        var stored = Assert.Single(AnnotationPersistenceService.Load(path));
        Assert.Equal(annotation.Id, stored.Id);
        Assert.Equal(annotation.Rectangles, stored.Rectangles);

        var renderer = new PdfRenderService();
        using var image = renderer.Render(path, 1);
        Assert.Equal(600, image.Width);
        Assert.Equal(800, image.Height);
        Assert.True(image.ColorType is SKColorType.Bgra8888 or SKColorType.Rgba8888);
        Assert.True(image.AlphaType is SKAlphaType.Opaque or SKAlphaType.Premul);
        renderer.ExportFlattened(path, output, 2, [stored]);
        using var exported = PdfDocument.Open(output);
        Assert.Equal(2, exported.NumberOfPages);
        Assert.Equal(original, File.ReadAllBytes(path));
        using var renderedExport = renderer.Render(output, 1);
        using var pixels = SKBitmap.FromImage(renderedExport);
        var bounds = stored.Rectangles[0];
        var pixel = pixels.GetPixel((int)(bounds.X * pixels.Width) + 1, (int)(bounds.Y * pixels.Height) + 1);
        Assert.True(pixel.Red > pixel.Blue);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}

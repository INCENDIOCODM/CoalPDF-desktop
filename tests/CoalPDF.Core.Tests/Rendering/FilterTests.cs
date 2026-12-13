using System.Numerics;
using SkiaSharp;
using Xunit;

namespace CoalPDF.Core.Tests;

public sealed class FilterTests
{
    [Theory]
    [InlineData(255, 255, 255)]
    [InlineData(0, 0, 0)]
    [InlineData(30, 155, 211)]
    public void DifferentLiveSettingsApplyToTheSameRaster(byte red, byte green, byte blue)
    {
        using var pixels = new SKBitmap(1, 1);
        pixels.SetPixel(0, 0, new SKColor(red, green, blue));
        using var raster = SKImage.FromBitmap(pixels);
        using var output = new SKBitmap(1, 1);
        using var canvas = new SKCanvas(output);
        foreach (var settings in new[]
        {
            ColorFilterSettings.Original, new ColorFilterSettings(BlackLevel: 0),
            new ColorFilterSettings(Brightness: .16f),
            new ColorFilterSettings(Contrast: .12f),
            new ColorFilterSettings(Warmth: .64f),
            new ColorFilterSettings(InvertStrength: .45f),
            new ColorFilterSettings(Grayscale: .8f),
            new ColorFilterSettings(Dark: false, Hue: -145),
            new ColorFilterSettings(Warmth: .32f, Hue: 67, Contrast: .1f),
            new ColorFilterSettings(BackgroundTint: "#191E26", ForegroundTint: "#D8DEE9", ImagePreservation: .18f),
            ThemePresetService.BuiltIn.Single(theme => theme.Name.StartsWith("E-Ink")).Filters
        })
        {
            using var filter = SkiaShaderFactory.Create(settings);
            using var paint = new SKPaint { ColorFilter = filter };
            canvas.DrawImage(raster, 0, 0, paint);
            var actual = output.GetPixel(0, 0);
            var expected = ColorFilterMath.Apply(settings, new Vector3(red, green, blue) / 255) * 255;
            Assert.InRange(Math.Abs(actual.Red - expected.X), 0, 1);
            Assert.InRange(Math.Abs(actual.Green - expected.Y), 0, 1);
            Assert.InRange(Math.Abs(actual.Blue - expected.Z), 0, 1);
        }
    }

    [Theory]
    [InlineData(0, 1, 0, 0)]
    [InlineData(120, 0, 1, 0)]
    [InlineData(-120, 0, 0, 1)]
    [InlineData(180, 0, 1, 1)]
    [InlineData(-180, 0, 1, 1)]
    public void HueRotatesSaturatedColorsAndKeepsNeutrals(float degrees, float red, float green, float blue)
    {
        var filter = ColorFilterSettings.Original with { Hue = degrees };
        Assert.InRange(Vector3.Distance(new(red, green, blue), filter.Apply(Vector3.UnitX)), 0, .00001);
        Assert.Equal(new Vector3(.5f), filter.Apply(new(.5f)));
    }

    [Fact]
    public void AmoledInvertsWhiteAndBlackAndKeepsSaturatedColors()
    {
        var filter = ThemePresetService.BuiltIn.Single(p => p.Name.StartsWith("AMOLED")).Filters;
        Assert.Equal(Vector3.Zero, filter.Apply(Vector3.One));
        Assert.InRange(Vector3.Distance(new Vector3(232, 236, 239) / 255, filter.Apply(Vector3.Zero)), 0, .00001);
        var photoColor = new Vector3(.12f, .61f, .83f);
        Assert.InRange(Vector3.Distance(photoColor, filter.Apply(photoColor)), 0, .00001);
    }

    [Fact]
    public void OriginalAndZeroInvertStrengthPreservePageColors()
    {
        var color = new Vector3(.25f, .48f, .52f);
        Assert.InRange(Vector3.Distance(color, ColorFilterSettings.Original.Apply(color)), 0, .00001);
        Assert.InRange(Vector3.Distance(color, new ColorFilterSettings(InvertStrength: 0).Apply(color)), 0, .00001);
    }

    [Fact]
    public void WarmthReducesBlueAndGrayscaleEqualizesChannels()
    {
        var warm = (ColorFilterSettings.Original with { Warmth = 1 }).Apply(new Vector3(.65f));
        Assert.True(warm.X > warm.Y && warm.Y > warm.Z);
        var gray = (ColorFilterSettings.Original with { Grayscale = 1 }).Apply(new Vector3(.2f, .4f, .8f));
        Assert.Equal(gray.X, gray.Y);
        Assert.Equal(gray.Y, gray.Z);
    }

    [Fact]
    public void SkiaFilterProducesSameOutputAsReferenceMath()
    {
        var filters = new ColorFilterSettings(Warmth: .24f, Contrast: .1f, BlackLevel: .04f);
        using var filter = SkiaShaderFactory.Create(filters);
        using var output = new SKBitmap(1, 1);
        using var canvas = new SKCanvas(output);
        var input = new SKColor(224, 218, 220);
        using var paint = new SKPaint { ColorFilter = filter, Color = input };
        canvas.DrawRect(0, 0, 1, 1, paint);
        var actual = output.GetPixel(0, 0);
        var expected = filters.Apply(new Vector3(input.Red, input.Green, input.Blue) / 255) * 255;
        Assert.InRange(Math.Abs(actual.Red - expected.X), 0, 1);
        Assert.InRange(Math.Abs(actual.Green - expected.Y), 0, 1);
        Assert.InRange(Math.Abs(actual.Blue - expected.Z), 0, 1);
    }

}

using System.Numerics;
using SkiaSharp;
using Xunit;

namespace CoalPDF.Core.Tests;

public sealed class ContentAndThemeTests
{
    [Fact]
    public void MarginTrimKeepsContentAndLeavesBlankPagesIntact()
    {
        using var bitmap = new SKBitmap(200, 200);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using (var blank = SKImage.FromBitmap(bitmap))
            Assert.Equal(PageContentBounds.Full, PageContentBounds.Find(blank));
        using var paint = new SKPaint { Color = SKColors.Black };
        canvas.DrawRect(40, 50, 100, 95, paint);
        using var image = SKImage.FromBitmap(bitmap);
        var crop = PageContentBounds.Find(image);
        Assert.InRange(crop.X, .15f, .199f);
        Assert.InRange(crop.Y, .20f, .249f);
        Assert.True(crop.X + crop.Width > .7f && crop.Y + crop.Height > .725f);
        Assert.InRange(crop.Width, .50f, .60f);
    }

    [Fact]
    public void CuratedThemesAndImagePreservationApplyTheirSpecificPalettes()
    {
        Assert.Equal(10, ThemePresetService.BuiltIn.Count);
        var solarized = ThemePresetService.BuiltIn.Single(theme => theme.Name == "Solarized Dark").Filters;
        Assert.InRange(Vector3.Distance(new Vector3(0, 43, 54) / 255, solarized.Apply(Vector3.One)), 0, .00001);
        Assert.InRange(Vector3.Distance(new Vector3(147, 161, 161) / 255, solarized.Apply(Vector3.Zero)), 0, .00001);
        var color = new Vector3(.8f, .2f, .1f);
        Assert.Equal(color, solarized.Apply(color));
        Assert.True(Vector3.Distance(color, (solarized with { ImagePreservation = 0 }).Apply(color)) > .25f);
        Assert.False(ColorFilterMath.IsHexColor("#abcdefg"));
        Assert.True(ColorFilterMath.IsHexColor("#ABCDEF"));
    }
}

using Avalonia.Platform;
using SkiaSharp;

namespace CoalPDF.Desktop.Assets;

internal static class StudioTypeface
{
    private static readonly Lazy<SKTypeface> Typeface = new(() =>
    {
        using var stream = AssetLoader.Open(new Uri("avares://Avalonia.Fonts.Inter/Assets/Inter-Regular.ttf"));
        using var data = SKData.Create(stream);
        return SKTypeface.FromData(data) ?? SKTypeface.Default;
    });

    public static SKTypeface Annotations => Typeface.Value;
}

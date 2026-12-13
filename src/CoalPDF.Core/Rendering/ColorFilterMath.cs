using System.Numerics;

namespace CoalPDF.Core;

public static class ColorFilterMath
{
    private static readonly Vector3 Weights = new(.2126f, .7152f, .0722f);

    public static Vector3 Apply(ColorFilterSettings filters, Vector3 rgb)
    {
        var linear = Map(rgb, Linearize);
        var oklab = ToOklab(linear);
        var lightness = Math.Clamp(oklab.X, 0, 1);
        var chroma = MathF.Sqrt(oklab.Y * oklab.Y + oklab.Z * oklab.Z);
        var spread = Math.Max(rgb.X, Math.Max(rgb.Y, rgb.Z)) - Math.Min(rgb.X, Math.Min(rgb.Y, rgb.Z));
        var preserve = filters.ImagePreservation * Math.Max(SmoothStep(.055f, .32f, spread), SmoothStep(.035f, .16f, chroma));
        var amount = (filters.Dark ? filters.InvertStrength : filters.TintPaper ? 1 : 0) * (1 - preserve);
        var tone = filters.Dark ? 1 - MathF.Pow(lightness, 1.12f) : lightness;
        tone += .12f * tone * (1 - tone) * (1 - tone);
        var natural = WriteTones(filters);
        var tinted = Vector3.Lerp(natural.Low, natural.High, tone * tone * tone);
        rgb = Vector3.Lerp(rgb, Map(tinted, Encode), amount);
        rgb = Vector3.Lerp(rgb, new Vector3(Vector3.Dot(rgb, Weights)), filters.Grayscale);
        rgb *= new Vector3(1 + filters.Warmth * .08f, 1 - filters.Warmth * .06f, 1 - filters.Warmth * .33f);
        if (filters.Hue != 0) rgb = RotateHue(rgb, filters.Hue);
        return Vector3.Clamp(rgb * (1 + filters.Contrast) +
            new Vector3(filters.Brightness - .5f * filters.Contrast), Vector3.Zero, Vector3.One);
    }

    private static Vector3 RotateHue(Vector3 rgb, float degrees)
    {
        // Rotate in HSV while preserving the minimum and maximum RGB channels.
        var high = Math.Max(rgb.X, Math.Max(rgb.Y, rgb.Z));
        var low = Math.Min(rgb.X, Math.Min(rgb.Y, rgb.Z));
        var chroma = high - low;
        if (chroma <= .000001f) return rgb;
        var sector = high == rgb.X ? (rgb.Y - rgb.Z) / chroma :
            high == rgb.Y ? (rgb.Z - rgb.X) / chroma + 2 : (rgb.X - rgb.Y) / chroma + 4;
        sector += degrees / 60;
        return new Vector3(low) + chroma * new Vector3(Channel(sector), Channel(sector + 4), Channel(sector + 2));
    }

    private static float Channel(float sector)
    {
        var wrapped = sector - 6 * MathF.Floor(sector / 6);
        return Math.Clamp(MathF.Abs(wrapped - 3) - 1, 0, 1);
    }

    internal static (Vector3 Low, Vector3 High) WriteTones(ColorFilterSettings filters)
    {
        var background = Parse(filters.BackgroundTint, filters.Dark ? new(filters.BlackLevel) : Vector3.One);
        var foreground = Parse(filters.ForegroundTint, filters.Dark ? Vector3.One : Vector3.Zero);
        var tones = filters.Dark ? (background, foreground) : (foreground, background);
        return (Map(tones.Item1, Linearize), Map(tones.Item2, Linearize));
    }

    public static bool IsHexColor(string? text) => text is { Length: 7 } && text[0] == '#' &&
        text.AsSpan(1).IndexOfAnyExcept("0123456789abcdefABCDEF") == -1;

    private static Vector3 Parse(string? text, Vector3 fallback)
    {
        if (!IsHexColor(text)) return fallback;
        var rgb = Convert.ToInt32(text![1..], 16);
        return new Vector3(rgb >> 16, (rgb >> 8) & 255, rgb & 255) / 255;
    }

    private static Vector3 ToOklab(Vector3 linear)
    {
        var l = MathF.Cbrt(Vector3.Dot(linear, new(.41222147f, .53633254f, .05144599f)));
        var m = MathF.Cbrt(Vector3.Dot(linear, new(.21190350f, .68069955f, .10739696f)));
        var s = MathF.Cbrt(Vector3.Dot(linear, new(.08830246f, .28171884f, .62997870f)));
        return new(.21045426f * l + .79361779f * m - .00407205f * s,
            1.97799850f * l - 2.42859221f * m + .45059371f * s,
            .02590404f * l + .78277177f * m - .80867577f * s);
    }

    private static Vector3 Map(Vector3 value, Func<float, float> map) => new(map(value.X), map(value.Y), map(value.Z));
    private static float Linearize(float x) => x <= .04045f ? x / 12.92f : MathF.Pow((x + .055f) / 1.055f, 2.4f);
    private static float Encode(float x) => x <= .0031308f ? x * 12.92f : 1.055f * MathF.Pow(x, 1f / 2.4f) - .055f;

    private static float SmoothStep(float low, float high, float value)
    {
        var t = Math.Clamp((value - low) / (high - low), 0, 1);
        return t * t * (3 - 2 * t);
    }
}

using System.Runtime.CompilerServices;
using SkiaSharp;

namespace CoalPDF.Core;

public static class SkiaShaderFactory
{
    private const string FilterCode = """
        uniform float dark, brightness, contrast, warmth, strength, grayscale, imagePreservation, tintPaper;
        uniform float hueTurns;
        uniform float3 lowTone, highTone;

        float3 linearize(float3 c) {
            return mix(c / 12.92, pow((c + 0.055) / 1.055, float3(2.4)), step(0.04045, c));
        }
        float3 encode(float3 c) {
            return mix(c * 12.92, 1.055 * pow(c, float3(1.0 / 2.4)) - 0.055, step(0.0031308, c));
        }
        float3 toOklab(float3 linear) {
            float l = pow(dot(linear, float3(0.41222147, 0.53633254, 0.05144599)), 1.0 / 3.0);
            float m = pow(dot(linear, float3(0.21190350, 0.68069955, 0.10739696)), 1.0 / 3.0);
            float s = pow(dot(linear, float3(0.08830246, 0.28171884, 0.62997870)), 1.0 / 3.0);
            return float3(0.21045426 * l + 0.79361779 * m - 0.00407205 * s,
                1.97799850 * l - 2.42859221 * m + 0.45059371 * s,
                0.02590404 * l + 0.78277177 * m - 0.80867577 * s);
        }
        float3 rotateHue(float3 rgb) {
            float high = max(rgb.r, max(rgb.g, rgb.b));
            float low = min(rgb.r, min(rgb.g, rgb.b));
            float chroma = high - low;
            if (chroma <= 0.000001) return rgb;
            float sector = high == rgb.r ? (rgb.g - rgb.b) / chroma :
                high == rgb.g ? (rgb.b - rgb.r) / chroma + 2.0 : (rgb.r - rgb.g) / chroma + 4.0;
            float3 wrapped = 6.0 * fract(sector / 6.0 + hueTurns + float3(0.0, 2.0/3.0, 1.0/3.0));
            return low + chroma * clamp(abs(wrapped - 3.0) - 1.0, 0.0, 1.0);
        }
        half4 main(half4 pageColor) {
            float alpha = pageColor.a;
            float3 rgb = float3(pageColor.rgb) / max(alpha, 0.0001);
            float3 weights = float3(0.2126, 0.7152, 0.0722);
            float3 oklab = toOklab(linearize(rgb));
            float lightness = clamp(oklab.x, 0.0, 1.0);
            float spread = max(max(rgb.r, rgb.g), rgb.b) - min(min(rgb.r, rgb.g), rgb.b);
            float preserve = imagePreservation * max(smoothstep(0.055, 0.32, spread),
                smoothstep(0.035, 0.16, length(oklab.yz)));
            float amount = mix(tintPaper, strength, dark) * (1.0 - preserve);
            float tone = mix(lightness, 1.0 - pow(lightness, 1.12), dark);
            tone += 0.12 * tone * (1.0 - tone) * (1.0 - tone);
            rgb = mix(rgb, encode(mix(lowTone, highTone, tone * tone * tone)), amount);
            rgb = mix(rgb, float3(dot(rgb, weights)), grayscale);
            rgb *= float3(1.0 + warmth * 0.08, 1.0 - warmth * 0.06, 1.0 - warmth * 0.33);
            if (hueTurns != 0.0) rgb = rotateHue(rgb);
            rgb = clamp(rgb * (1.0 + contrast) + brightness - 0.5 * contrast, 0.0, 1.0);
            return half4(rgb * alpha, alpha);
        }
        """;

    private static readonly Lazy<SKRuntimeEffect> ReadingEffect = new(() =>
        SKRuntimeEffect.CreateColorFilter(FilterCode, out var error) ?? throw new InvalidOperationException(error));

    private static readonly ConditionalWeakTable<ColorFilterSettings, SKColorFilter> SharedFilters = new();

    // A render pass borrows the filter for its immutable settings snapshot.
    public static SKColorFilter Borrow(ColorFilterSettings filters) => SharedFilters.GetValue(filters, Create);

    public static SKColorFilter Create(ColorFilterSettings filters)
    {
        var effect = ReadingEffect.Value;
        var (low, high) = ColorFilterMath.WriteTones(filters);
        var uniforms = new SKRuntimeEffectUniforms(effect)
        {
            ["dark"] = filters.Dark ? 1f : 0f, ["brightness"] = filters.Brightness,
            ["contrast"] = filters.Contrast, ["warmth"] = filters.Warmth, ["strength"] = filters.InvertStrength,
            ["grayscale"] = filters.Grayscale, ["imagePreservation"] = filters.ImagePreservation,
            ["tintPaper"] = filters.TintPaper ? 1f : 0f,
            ["hueTurns"] = filters.Hue / 360,
            ["lowTone"] = new[] { low.X, low.Y, low.Z }, ["highTone"] = new[] { high.X, high.Y, high.Z }
        };
        return effect.ToColorFilter(uniforms);
    }
}

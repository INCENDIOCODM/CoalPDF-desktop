using System.Numerics;

namespace CoalPDF.Core;

public sealed record ColorFilterSettings(
    bool Dark = true, float Brightness = 0, float Contrast = 0,
    float Warmth = 0, float InvertStrength = 1, float Grayscale = 0, float BlackLevel = .055f, string? BackgroundTint = null, string? ForegroundTint = null,
    float ImagePreservation = 1, bool TintPaper = false, float Hue = 0)
{
    public static ColorFilterSettings Original { get; } = new(Dark: false);

    public Vector3 Apply(Vector3 rgb) => ColorFilterMath.Apply(this, rgb);
}

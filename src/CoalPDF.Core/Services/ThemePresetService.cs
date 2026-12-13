namespace CoalPDF.Core;

public static class ThemePresetService
{
    public static IReadOnlyList<ThemePreset> BuiltIn { get; } =
    [
        Dark("AMOLED Pure Black", "#000000", "#E8ECEF"),
        Dark("Midnight Slate", "#12161C", "#DCE3EC"),
        Dark("Nordic Frost", "#191E26", "#D8DEE9"),
        Dark("Warm Sepia Night", "#1C1712", "#E6D7C3", warmth: .26f),
        Dark("Amber Eye-Care (Zero Blue)", "#17110B", "#F2C98A", warmth: .6f, grayscale: .12f),
        Dark("Forest Matcha Dark", "#111915", "#D4E4D9"),
        Dark("Catppuccin Mocha", "#1E1E2E", "#CDD6F4"),
        Dark("Solarized Dark", "#002B36", "#93A1A1"),
        new("E-Ink Matte Daylight", new(Dark: false, BackgroundTint: "#F2EFE9", ForegroundTint: "#1E1E1E",
            ImagePreservation: 1, TintPaper: true, Hue: 0)),
        new("Original Unfiltered PDF", ColorFilterSettings.Original)
    ];

    // Each preset defines a whole filter snapshot, so a previous preset's adjustments cannot leak through.
    private static ThemePreset Dark(string name, string background, string foreground, float warmth = 0, float grayscale = 0) =>
        new(name, new(Dark: true, Brightness: 0, Contrast: 0, Warmth: warmth, InvertStrength: 1,
            Grayscale: grayscale, BackgroundTint: background, ForegroundTint: foreground, ImagePreservation: 1, Hue: 0));
}

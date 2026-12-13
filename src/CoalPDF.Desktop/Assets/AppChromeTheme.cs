using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace CoalPDF.Desktop.Assets;

internal sealed record AppChromeTheme(string Name, bool Light, string Canvas, string Surface, string Raised,
    string Border, string Accent, string HoverAccent, string Active, string Ink, string Muted)
{
    internal static readonly AppChromeTheme[] All =
    [
        new("Adobe Spectrum Dark", false, "#1C2328", "#252A2F", "#2D3338", "#363D43", "#5A99EB", "#74ACF4", "#273A4B", "#F0F1F2", "#BEC3C8"),
        new("Adobe Spectrum Light — Porcelain & Sky Blue", true, "#EEF2F6", "#FFFFFF", "#F4F7FA", "#DCE3EC", "#1473E6", "#1265C8", "#E6F1FE", "#18202A", "#5C6B7E"),
        new("Midnight Graphite", false, "#0F1218", "#161B24", "#202735", "#2B3443", "#4DA6FF", "#8CC8FF", "#1A2D42", "#E9EFF8", "#A3AFC0"),
        new("Warm Paper Sepia", false, "#191613", "#211D19", "#2D261F", "#40352A", "#D99B52", "#F0B977", "#443021", "#F2E7D9", "#B9A894"),
        new("Nordic Slate Blue", false, "#1B2028", "#232933", "#2D3543", "#3A4657", "#5E9EFF", "#92BFFF", "#293E5B", "#ECF1F8", "#A5B1C2")
    ];

    public static AppChromeTheme FromName(string? name, bool? light = null)
    {
        name = name switch
        {
            "Obsidian & Teal" or "AMOLED Pure Black & Sky Blue" => All[0].Name,
            "Porcelain & Sky Blue" or "Alabaster & Ice Azure" => All[1].Name,
            "Midnight Graphite & Ice Blue" => All[2].Name,
            _ => name
        };
        return All.FirstOrDefault(theme => theme.Name == name && (light is null || theme.Light == light)) ??
            All[light == true ? 1 : 0];
    }

    public static IBrush Brush(string name, IBrush? fallback = null) =>
        Application.Current?.Resources.TryGetResource(name, null, out var value) == true && value is IBrush brush
            ? brush : fallback ?? Brushes.Transparent;

    public void Apply()
    {
        if (Application.Current is not { } application) return;
        var resources = application.Resources;
        void Set(string name, string color) => resources[name] = new SolidColorBrush(Color.Parse(color));
        var studioDark = this == All[0];
        Set("CanvasBrush", Canvas);
        Set("TitleBrush", studioDark ? "#1B2228" : Surface);
        Set("RibbonBrush", studioDark ? "#23292E" : Surface);
        Set("RailBrush", studioDark ? "#1B2227" : Surface);
        Set("StatusBrush", studioDark ? "#252B30" : Surface);
        Set("BrandBrush", studioDark ? "#2796A9" : Accent);
        Set("TabBrush", studioDark ? "#252C32" : Raised);
        Set("ReaderSelectionBrush", studioDark ? "#30363B" : Active);
        Set("GradingFillBrush", Light ? "#65798C" : "#A3A8AC");
        Set("GradingTrackBrush", Light ? "#DCE3EC" : "#3C4247");
        Set("GradingThumbBrush", Light ? "#F7FAFD" : "#A9ADB0");
        Set("DockBrush", Surface);
        Set("RaisedBrush", Raised);
        Set("DividerBrush", Border);
        Set("BorderSubtleBrush", Border);
        Set("AccentBrush", Accent);
        Set("AccentInkBrush", HoverAccent);
        Set("AccentHoverBrush", HoverAccent);
        Set("PdfBadgeBrush", Light ? "#FCE9E9" : "#3A252A");
        Set("PdfBadgeInkBrush", Light ? "#A62D3E" : "#FFA0A7");
        Set("AccentLabelBrush", "#FFFFFF");
        Set("ActiveBrush", Active);
        Set("HoverBrush", Raised);
        Set("TextBrush", Ink);
        Set("MutedBrush", Muted);
        Set("DangerBrush", "#C42B1C");
        resources["SystemAccentColor"] = Color.Parse(Accent);
        application.RequestedThemeVariant = Light ? ThemeVariant.Light : ThemeVariant.Dark;
    }
}

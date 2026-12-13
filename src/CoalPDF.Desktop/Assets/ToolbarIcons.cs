using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace CoalPDF.Desktop.Assets;

internal static class ToolbarIcons
{
    public static void Apply(params Control[] toolbars)
    {
        foreach (var button in toolbars.SelectMany(toolbar => toolbar.GetLogicalDescendants()).OfType<Button>())
        {
            if (button.Content is not string label || label.Length == 0 ||
                button.Name is "RibbonZoom" or "AutoSpeedButton" or "TimerButton") continue;
            var shape = button.Name is "FitWidth" or "FitPage" ? null : FindShape(label);
            if (shape is null) continue;
            var icon = new PathIcon { Data = Geometry.Parse(shape), Width = 14, Height = 14, Classes = { "studio-icon" } };
            var iconOnly = label is "+" or "−" or "‹" or "›" || button.Classes.Contains("icon-button");
            if (string.IsNullOrEmpty(AutomationProperties.GetName(button)))
                AutomationProperties.SetName(button, ToolTip.GetTip(button)?.ToString() ?? label);
            button.Content = iconOnly ? icon : new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 5,
                Children = { icon, new TextBlock { Text = label.TrimStart('◐', '↶', '↷', ' '), VerticalAlignment = VerticalAlignment.Center } }
            };
        }
    }

    private static string? FindShape(string label) => label switch
    {
        "+" => "M6,1 H8 V6 H13 V8 H8 V13 H6 V8 H1 V6 H6 Z",
        "−" => "M1,6 H13 V8 H1 Z",
        "‹" => "M9,1 L10,2 5,7 10,12 9,13 3,7 Z",
        "›" => "M5,1 L11,7 5,13 4,12 9,7 4,2 Z",
        "Commands" => "F0 M1,2 H13 V12 H1 Z M2,3 H12 V11 H2 Z M4,5 L7,7 4,9 3.5,8 5,7 3.5,6 Z M8,8 H10 V9 H8 Z",
        "Inspector" => "F0 M1,1 H13 V13 H1 Z M2,2 H8 V12 H2 Z M9,2 H12 V12 H9 Z",
        "Save" => "F0 M1,1 H10 L13,4 V13 H1 Z M2,2 V12 H12 V4.5 L9.5,2 Z M4,2 H8 V5 H4 Z M4,8 H10 V12 H4 Z M5,9 H9 V12 H5 Z",
        "Recent" => "F0 M7,1 A6,6 0 1 1 6.99,1 Z M7,2 A5,5 0 1 0 7.01,2 Z M6.5,3 H7.5 V6.7 L10,8 9.5,9 6.5,7.3 Z",
        "Export" or "Extract pages" => "M6.5,1 H7.5 V8 L10,5.5 11,6.5 7,10.5 3,6.5 4,5.5 6.5,8 Z M1,10 H2 V12 H12 V10 H13 V13 H1 Z",
        "Single" or "Thumbnail grid" or "Book" or "Split" or "Continuous" => "F0 M1,1 H13 V13 H1 Z M2,2 H6.5 V12 H2 Z M7.5,2 H12 V12 H7.5 Z",
        "Fit width" or "Fit Width" => "M1,2 H2 V12 H1 Z M12,2 H13 V12 H12 Z M3,7 L6,4 V6.5 H8 V4 L11,7 L8,10 V7.5 H6 V10 Z",
        "Fit page" or "Fit Page" => "M1,1 H5 V2 H2 V5 H1 Z M9,1 H13 V5 H12 V2 H9 Z M1,9 H2 V12 H5 V13 H1 Z M12,9 H13 V13 H9 V12 H12 Z",
        "Hand Pan" => "F0 M4,7 V3 C4,1 6,1 6,3 V6 H7 V2 H8 V6 H9 V3 H10 V7 H11 V5 H12 V9 L10,13 H5 L2,8 3,7 5,9 Z",
        "Text Select" => "F0 M2,1 L12,8 L8,8 L10,12 L7.8,13 L5.8,9 L2,12 Z M3,3 V9.5 L6.2,7.2 L8.4,11.5 L8.7,11.3 L6.7,7 H9 Z",
        "Highlight text" => "M2,2 H12 V3.4 H7.6 V9.5 H6.4 V3.4 H2 Z M1,11 H13 V12.5 H1 Z",
        "Text box" => "M2,2 H12 V4 H11 V3 H7.5 V11 H10 V12 H4 V11 H6.5 V3 H3 V4 H2 Z",
        "Pen" or "Highlighter" => "F0 M2,10 L10,2 12,4 4,12 1,13 Z M3,10.5 L10,3.5 10.5,4 3.6,11 Z",
        "Rectangle" => "F0 M1,2 H13 V12 H1 Z M2,3 H12 V11 H2 Z",
        "Ellipse" => "F0 M1,7 A6,5 0 1 1 13,7 A6,5 0 1 1 1,7 Z M2,7 A5,4 0 1 1 12,7 A5,4 0 1 1 2,7 Z",
        "Delete selected" or "Delete" or "Eraser" => "F0 M2,3 H5 V1 H9 V3 H12 V4 H11 V13 H3 V4 H2 Z M4,4 V12 H10 V4 Z M6,2 V3 H8 V2 Z",
        "Sticky note" or "Stamp" or "Duplicate" => "F0 M2,1 H12 V10 L9,13 H2 Z M3,2 V12 H8 V9 H11 V2 Z M5,4 H9 V5 H5 Z M5,6 H9 V7 H5 Z",
        "Callout arrow" => "M1,11 L10,2 H6 V1 H12 V7 H11 V3 L2,12 Z",
        "Trim Margins" => "M3,1 H4 V10 H13 V11 H10 V13 H9 V11 H3 V4 H1 V3 H3 Z M6,3 H11 V8 H10 V4 H6 Z",
        "Reading Ruler" => "F0 M1,4 H13 V10 H1 Z M2,5 V9 H12 V5 H10 V7 H9 V5 H7 V8 H6 V5 H4 V7 H3 V5 Z",
        _ when label.Contains("Rotate") => "M2,3 H5 V4 H3.5 C6,1 11,1 13,6 C15,12 6,15 2,10 L3,9 C6,13 12,11 12,7 C12,3 7,2 4,5 H6 V6 H1 V2 H2 Z",
        _ when label.Contains("Smart dark") || label is "Invert" or "Warmth" or "Grayscale" =>
            "M8,1 A6,6 0 1 0 13,10 A6,6 0 0 1 8,1 Z",
        _ => null
    };
}

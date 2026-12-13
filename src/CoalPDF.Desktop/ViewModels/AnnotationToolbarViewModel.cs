using CoalPDF.Core;
using CoalPDF.Desktop.Controls;

namespace CoalPDF.Desktop.ViewModels;

internal sealed class AnnotationToolbarViewModel
{
    public ReaderTool Tool { get; set; } = ReaderTool.Pen;
    public AnnotationStyle Style { get; set; } = AnnotationStyle.Default;
    public static IReadOnlyList<string> InkColors { get; } = ["#26979F", "#F1BA60", "#E97A7A", "#87A8ED", "#E6EAF0"];
}

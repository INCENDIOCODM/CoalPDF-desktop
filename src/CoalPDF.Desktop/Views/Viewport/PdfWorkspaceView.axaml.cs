using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CoalPDF.Desktop.Views.Viewport;

public sealed class PdfWorkspaceView : UserControl
{
    public PdfWorkspaceView() => AvaloniaXamlLoader.Load(this);
}

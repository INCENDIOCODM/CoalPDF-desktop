using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace CoalPDF.Desktop.Views.Chrome;

public sealed class StatusBarView : UserControl
{
    public StatusBarView() => AvaloniaXamlLoader.Load(this);
}

using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CoalPDF.Desktop.Assets;

namespace CoalPDF.Desktop.Views.Overlays;

internal sealed class SelectionToolbar : Border
{
    private readonly StackPanel tools = new() { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center };

    public SelectionToolbar()
    {
        Background = AppChromeTheme.Brush("RaisedBrush");
        BorderBrush = AppChromeTheme.Brush("BorderSubtleBrush");
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(16);
        Padding = new Thickness(6, 2);
        BoxShadow = BoxShadows.Parse("0 5 18 0 #55000000");
        Child = tools;
        Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(125) }];
    }

    public void AddDivider() => tools.Children.Add(new Border { Classes = { "tool-divider" } });

    public void AddSwatch(string name, string color, Func<Task> action)
    {
        var swatch = new Border
        {
            Width = 16, Height = 16, CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.Parse(color)),
            BorderBrush = Brushes.White, BorderThickness = new Thickness(.5),
            RenderTransform = new ScaleTransform(1, 1)
        };
        var button = MakeButton(name, action);
        button.Width = 23;
        button.Padding = new Thickness(0);
        button.Content = swatch;
        button.PointerEntered += (_, _) => swatch.RenderTransform = new ScaleTransform(1.14, 1.14);
        button.PointerExited += (_, _) => swatch.RenderTransform = new ScaleTransform(1, 1);
    }

    public void AddAction(string label, string geometry, Func<Task> action)
    {
        var button = MakeButton(label, action);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
        content.Children.Add(new PathIcon { Data = Geometry.Parse(geometry), Width = 11, Height = 11 });
        content.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        button.Content = content;
    }

    private Button MakeButton(string name, Func<Task> action)
    {
        var button = new Button { Focusable = false, Classes = { "compact", "ghost" },
            Padding = new Thickness(4, 2) };
        Avalonia.Automation.AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        button.Click += async (_, _) => await action();
        tools.Children.Add(button);
        return button;
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace CoalPDF.Desktop.Views.Overlays;

internal sealed record PaletteCommand(string Label, Func<Task> Execute);

internal sealed class CommandPalette : Window
{
    public CommandPalette(IReadOnlyList<PaletteCommand> commands, Func<string, PaletteCommand?> pageCommand)
    {
        Title = "Command palette";
        Width = 565;
        Height = 438;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var query = new TextBox { PlaceholderText = "Search commands or type :42 to jump" };
        var results = new ListBox
        {
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<PaletteCommand>((command, _) =>
                new TextBlock { Text = command?.Label })
        };

        void Refresh()
        {
            var text = query.Text?.Trim() ?? "";
            var jump = pageCommand(text);
            var matches = commands.Select(command => (Command: command, Score: Score(command.Label, text)))
                .Where(entry => entry.Score >= 0).OrderByDescending(entry => entry.Score).Select(entry => entry.Command);
            results.ItemsSource = (jump is null ? matches : matches.Prepend(jump)).ToArray();
            results.SelectedIndex = results.ItemCount > 0 ? 0 : -1;
        }

        query.TextChanged += (_, _) => Refresh();
        results.DoubleTapped += (_, _) => { if (results.SelectedItem is PaletteCommand action) Close(action); };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key is Key.Down or Key.Up)
            {
                if (results.ItemCount > 0)
                {
                    results.SelectedIndex = Math.Clamp(results.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, results.ItemCount - 1);
                    results.ScrollIntoView(results.SelectedIndex);
                }
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && results.SelectedItem is PaletteCommand action)
            {
                e.Handled = true;
                Close(action);
            }
            else if (e.Key == Key.Escape) Close();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(14), RowSpacing = 8 };
        Grid.SetRow(results, 1);
        grid.Children.Add(query);
        grid.Children.Add(results);
        Content = grid;
        Opened += (_, _) => query.Focus();
        Refresh();
    }

    private static int Score(string label, string query)
    {
        if (query.Length == 0) return 0;
        var exact = label.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (exact >= 0) return 1000 - exact;
        var index = 0;
        var score = 0;
        foreach (var character in query.Where(c => !char.IsWhiteSpace(c)))
        {
            var next = label.IndexOf(character.ToString(), index, StringComparison.OrdinalIgnoreCase);
            if (next < 0) return -1;
            score += next == index ? 8 : 1;
            index = next + 1;
        }
        return score;
    }
}

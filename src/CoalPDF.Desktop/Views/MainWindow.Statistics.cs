using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using CoalPDF.Core;

namespace CoalPDF.Desktop.Views;

public sealed partial class MainWindow
{
    private void ShowDocumentStats()
    {
        if (workspace.Active is not { } document) return;
        var order = document.PageOrder.ToArray();
        var number = PrimaryPane.Page;
        var current = order[number - 1];
        var rotation = current.Rotation + document.Rotations.GetValueOrDefault(number);
        var title = new TextBlock { Text = "Document statistics", Classes = { "section" }, FontSize = 14 };
        var details = new TextBlock { Text = "Reading document…", Classes = { "muted" } };
        var panel = new StackPanel { Spacing = 8, MinWidth = 244, Children = { title, details } };
        var flyout = new Flyout { Content = panel, Placement = PlacementMode.Top };
        var cancellation = new CancellationTokenSource();
        flyout.Closed += Cancel;
        flyout.ShowAt(PageCount);
        _ = LoadAsync();

        void Cancel(object? sender, EventArgs e) => cancellation.Cancel();

        async Task LoadAsync()
        {
            try
            {
                var summary = await Task.Run(() =>
                {
                    var statistics = order.GroupBy(slot => slot.Owner).ToDictionary(group => group.Key,
                        group => group.Key.Text.ReadStatistics(group.Select(slot => slot.Page), cancellation.Token));
                    var page = statistics[current.Owner].Pages[current.Page];
                    var total = order.Sum(slot => (long)statistics[slot.Owner].Pages[slot.Page].Words);
                    var remaining = order.Skip(number - 1).Sum(slot => (long)statistics[slot.Owner].Pages[slot.Page].Words);
                    return (page, total, remaining, fonts: statistics.Values.Sum(source => source.EmbeddedFonts));
                }, cancellation.Token);
                if (cancellation.IsCancellationRequested) return;
                var (width, height) = PageRotation.SwapsAxes(rotation)
                    ? (summary.page.Height, summary.page.Width) : (summary.page.Width, summary.page.Height);
                var minutes = Math.Ceiling(summary.remaining / 220d);
                var progress = 100d * number / order.Length;
                details.Text = $"Page {number} of {order.Length} · {progress:0.#}% through\n\n" +
                               $"Page size  {width:0.##} × {height:0.##} pt\n" +
                               $"Words  {summary.page.Words:N0} on page · {summary.total:N0} in document\n" +
                               $"Embedded fonts  {summary.fonts:N0}\n" +
                               (summary.total == 0 ? "Reading time unavailable without a text layer" : $"Reading time left  ~{minutes:N0} min at 220 words/min");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (!cancellation.IsCancellationRequested) details.Text = "Could not read statistics. " + ex.Message;
            }
            finally
            {
                flyout.Closed -= Cancel;
                cancellation.Dispose();
            }
        }
    }
}

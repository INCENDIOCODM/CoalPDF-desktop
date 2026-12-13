using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using CoalPDF.Core;
using CoalPDF.Desktop.Services;

namespace CoalPDF.Desktop.Views;

public sealed partial class MainWindow
{
    private readonly IAutoUpdateService updates = new AutoUpdateService(new VelopackUpdateBackend());
    private readonly CancellationTokenSource updateLifetime = new();
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromHours(4) };
    private bool restartForUpdate;
    private Button UpdateReadyButton => Part<Button>(StatusBar, nameof(UpdateReadyButton));

    private void WireUpdates()
    {
        updates.Changed += OnUpdateChanged;
        UpdateReadyButton.Click += (_, _) => RestartForUpdate();
        updateTimer.Tick += async (_, _) => await CheckInBackground();
        Opened += async (_, _) =>
        {
            updateTimer.Start();
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(8), updateLifetime.Token);
                UpdateReadyButton.IsVisible = updates.Status.State == UpdateState.ReadyToRestart;
                await CheckInBackground();
            }
            catch (OperationCanceledException) when (updateLifetime.IsCancellationRequested) { }
        };
        Closed += (_, _) =>
        {
            updateTimer.Stop();
            updates.Changed -= OnUpdateChanged;
            updateLifetime.Cancel();
        };
    }

    private Task CheckInBackground() => workspace.AutoCheckForUpdates
        ? updates.CheckAsync(workspace.AutoDownloadUpdates, updateLifetime.Token)
        : Task.CompletedTask;

    private void OnUpdateChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (updateLifetime.IsCancellationRequested) return;
        UpdateReadyButton.IsVisible = updates.Status.State == UpdateState.ReadyToRestart;
        if (updates.LastUpdateCheckUtc is { } checkedAt && workspace.LastUpdateCheckUtc != checkedAt)
        {
            workspace.LastUpdateCheckUtc = checkedAt;
            SaveSettings();
        }
    });

    private void AddUpdateMenuItems(MenuFlyout menu)
    {
        var item = new MenuItem { Header = "Check for updates…" };
        item.Click += async (_, _) => await ShowUpdates();
        menu.Items.Add(item);
    }

    private async Task ShowUpdates()
    {
        var dialog = new Window
        {
            Title = "CoalPDF updates", Width = 415, SizeToContent = SizeToContent.Height,
            CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var lastCheck = new TextBlock { Classes = { "muted" } };
        var autoCheck = new CheckBox { Content = "Check automatically", IsChecked = workspace.AutoCheckForUpdates };
        var autoDownload = new CheckBox { Content = "Download automatically", IsChecked = workspace.AutoDownloadUpdates };
        var check = new Button { Content = "Check again" };
        var download = new Button { Content = "Download update", IsVisible = false };
        var restart = new Button { Content = "Restart to update", IsVisible = false };
        var close = new Button { Content = "Close", IsCancel = true };
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20), Spacing = 8,
            Children =
            {
                status, lastCheck, autoCheck, autoDownload,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { check, download, restart, close }
                }
            }
        };

        autoCheck.Click += (_, _) => { workspace.AutoCheckForUpdates = autoCheck.IsChecked == true; SaveSettings(); };
        autoDownload.Click += (_, _) => { workspace.AutoDownloadUpdates = autoDownload.IsChecked == true; SaveSettings(); };
        check.Click += async (_, _) => await updates.CheckAsync(workspace.AutoDownloadUpdates, updateLifetime.Token);
        download.Click += async (_, _) => await updates.CheckAsync(true, updateLifetime.Token);
        close.Click += (_, _) => dialog.Close(false);
        restart.Click += (_, _) => dialog.Close(true);
        dialog.Opened += async (_, _) => await updates.CheckAsync(workspace.AutoDownloadUpdates, updateLifetime.Token);

        void Refresh()
        {
            var current = updates.Status;
            status.Text = current.State switch
            {
                UpdateState.Checking => "Checking for updates…",
                UpdateState.Available => $"CoalPDF {current.Version?.ToString(3)} is available.",
                UpdateState.Downloading => $"Downloading ({current.Progress}%)…",
                UpdateState.ReadyToRestart => $"CoalPDF {current.Version?.ToString(3)} is ready to restart.",
                UpdateState.UpToDate => "CoalPDF is up to date.",
                UpdateState.Portable => "Portable or unpacked build. Download a new copy from GitHub Releases.",
                UpdateState.Error => $"Update check failed. {current.Error}",
                _ => "Idle"
            };
            lastCheck.Text = workspace.LastUpdateCheckUtc is { } time ? $"Last checked {time.ToLocalTime():g}" : "No update checks recorded";
            check.IsEnabled = current.State is not (UpdateState.Checking or UpdateState.Downloading or UpdateState.Portable or UpdateState.ReadyToRestart);
            download.IsVisible = current.State == UpdateState.Available;
            restart.IsVisible = current.State == UpdateState.ReadyToRestart;
        }

        void RefreshOnUi() => Dispatcher.UIThread.Post(() => { if (dialog.IsVisible) Refresh(); });
        Refresh();
        updates.Changed += RefreshOnUi;
        bool shouldRestart;
        try { shouldRestart = await dialog.ShowDialog<bool>(this); }
        finally { updates.Changed -= RefreshOnUi; }
        if (shouldRestart) RestartForUpdate();
    }

    private void RestartForUpdate()
    {
        if (updates.Status.State != UpdateState.ReadyToRestart) return;
        if (!CanApplyUpdate())
        {
            SetStatus("Finish open dialogs and save organized copies before restarting.");
            return;
        }

        restartForUpdate = true;
        try { Close(); }
        finally { restartForUpdate = false; }
    }

    private bool CanApplyUpdate() =>
        !exporting && opening.CurrentCount > 0 && !OwnedWindows.Any(window => window.IsVisible) &&
        !workspace.Documents.Any(document => document.HasPageEdits);

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;

        var saved = SaveSettings();
        if (updates.Status.State != UpdateState.ReadyToRestart) return;
        if (saved && CanApplyUpdate() && updates.ScheduleApply(restartForUpdate)) return;
        if (restartForUpdate)
        {
            e.Cancel = true;
            if (updates.Status.Error is { } error) SetStatus(error);
        }
    }
}

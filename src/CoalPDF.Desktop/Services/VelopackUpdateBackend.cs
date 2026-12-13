using CoalPDF.Core;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace CoalPDF.Desktop.Services;

internal sealed class VelopackUpdateBackend : IUpdateBackend
{
    private const string DefaultRepository = "https://github.com/INCENDIOCODM/CoalPDF-desktop";
    private UpdateManager? manager;
    private UpdateInfo? candidate;

    private UpdateManager Manager => manager ??= CreateManager();

    public Version? InstalledVersion => VelopackLocator.Current.CurrentlyInstalledVersion?.Version;
    public bool IsPortable => VelopackLocator.Current.IsPortable || (InstalledVersion is not null && Manager.IsPortable);
    public Version? PendingVersion => Manager.UpdatePendingRestart?.Version.Version;

    public async Task<Version?> FindUpdateAsync()
    {
        candidate = await Manager.CheckForUpdatesAsync().ConfigureAwait(false);
        return candidate?.TargetFullRelease.Version.Version;
    }

    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken) =>
        Manager.DownloadUpdatesAsync(candidate ?? throw new InvalidOperationException("No update was selected."), progress, cancellationToken);

    public void ScheduleApply(bool restart) =>
        Manager.WaitExitThenApplyUpdates(
            Manager.UpdatePendingRestart ?? throw new InvalidOperationException("The downloaded update is missing."),
            silent: !restart, restart: restart, restartArgs: []);

    private static UpdateManager CreateManager()
    {
        var configured = Environment.GetEnvironmentVariable("COALPDF_UPDATE_REPOSITORY")?.Trim();
        var url = string.IsNullOrWhiteSpace(configured) ? DefaultRepository : configured;
        if (!url.Contains("://", StringComparison.Ordinal)) url = "https://github.com/" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var repository) || repository.Scheme != Uri.UriSchemeHttps ||
            !repository.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) || !repository.IsDefaultPort ||
            repository.UserInfo.Length != 0 || repository.Query.Length != 0 || repository.Fragment.Length != 0 ||
            repository.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Length != 2)
            throw new InvalidOperationException("Use a GitHub repository URL or owner/repository for COALPDF_UPDATE_REPOSITORY.");

        var token = Environment.GetEnvironmentVariable("COALPDF_UPDATE_GITHUB_TOKEN");
        return new(new GithubSource(repository.GetLeftPart(UriPartial.Path).TrimEnd('/'), token, prerelease: false),
            new UpdateOptions { AllowVersionDowngrade = false });
    }
}

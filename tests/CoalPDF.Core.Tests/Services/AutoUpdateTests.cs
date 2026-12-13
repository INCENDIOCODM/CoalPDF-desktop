using Xunit;

namespace CoalPDF.Core.Tests;

public sealed class AutoUpdateTests
{
    [Fact]
    public async Task ChecksDownloadsReportsProgressAndAppliesOnlyWhenRequested()
    {
        var backend = new Backend();
        var service = new AutoUpdateService(backend);
        var history = new List<UpdateStatus>();
        service.Changed += () => history.Add(service.Status);

        Assert.Equal(UpdateState.Idle, service.Status.State);
        Assert.False(service.ScheduleApply(restart: true));
        await service.CheckAsync(download: true);

        Assert.Equal(UpdateState.ReadyToRestart, service.Status.State);
        Assert.Equal(new Version(1, 2, 0), service.Status.Version);
        Assert.NotNull(service.LastUpdateCheckUtc);
        Assert.Equal(
            [UpdateState.Checking, UpdateState.Downloading, UpdateState.Downloading, UpdateState.ReadyToRestart],
            history.Select(status => status.State));
        Assert.Equal(38, history[2].Progress);
        Assert.Null(backend.Restart);
        Assert.True(service.ScheduleApply(restart: true));
        Assert.True(backend.Restart);
    }

    [Fact]
    public async Task ManualDownloadAndGracefulExitCanUseAnAlreadyDownloadedVersion()
    {
        var backend = new Backend();
        var service = new AutoUpdateService(backend);
        await service.CheckAsync(download: false);
        Assert.Equal(UpdateState.Available, service.Status.State);
        Assert.Equal(0, backend.Downloads);

        await service.CheckAsync(download: true);
        var freshService = new AutoUpdateService(backend);
        await freshService.CheckAsync(download: false);
        Assert.Equal(UpdateState.ReadyToRestart, freshService.Status.State);
        Assert.Null(freshService.LastUpdateCheckUtc);
        Assert.Equal(2, backend.Checks);
        Assert.True(freshService.ScheduleApply(restart: false));
        Assert.False(backend.Restart);
    }

    [Theory]
    [InlineData(true, "1.0.0")]
    [InlineData(false, null)]
    public async Task PortableAndUnpackedBuildsNeverCheckOrApply(bool portable, string? version)
    {
        var backend = new Backend { IsPortable = portable, InstalledVersion = version is null ? null : Version.Parse(version) };
        var service = new AutoUpdateService(backend);
        await service.CheckAsync(download: true);
        Assert.Equal(UpdateState.Portable, service.Status.State);
        Assert.False(service.ScheduleApply(restart: false));
        Assert.Equal(0, backend.Checks);
        Assert.Equal(0, backend.Downloads);
        Assert.Null(service.LastUpdateCheckUtc);
    }

    [Theory]
    [InlineData("1.10.0", "1.9.9", UpdateState.UpToDate)]
    [InlineData("1.10.0", "1.10.0", UpdateState.UpToDate)]
    [InlineData("1.9.9", "1.10.0", UpdateState.Available)]
    [InlineData("1.0.0", null, UpdateState.UpToDate)]
    public async Task ComparesStableVersionsNumerically(string installed, string? candidate, UpdateState expected)
    {
        var backend = new Backend
        {
            InstalledVersion = Version.Parse(installed),
            Candidate = candidate is null ? null : Version.Parse(candidate)
        };
        var service = new AutoUpdateService(backend);
        await service.CheckAsync(download: false);
        Assert.Equal(expected, service.Status.State);
    }

    [Fact]
    public async Task AConcurrentCheckIsIgnoredAndATransientFailureCanBeRetried()
    {
        var check = new TaskCompletionSource<Version?>();
        var backend = new Backend { Find = () => check.Task };
        var service = new AutoUpdateService(backend);
        var first = service.CheckAsync(download: true);
        await service.CheckAsync(download: true);
        Assert.Equal(1, backend.Checks);
        check.SetException(new IOException("Feed unavailable"));
        await first;
        Assert.Equal(new UpdateStatus(UpdateState.Error, Error: "Feed unavailable"), service.Status);

        backend.Find = null;
        await service.CheckAsync(download: true);
        Assert.Equal(UpdateState.ReadyToRestart, service.Status.State);
    }

    [Fact]
    public void UpdatePreferencesPersistAndDefaultToEnabled()
    {
        var directory = Directory.CreateTempSubdirectory("coalpdf-updates-");
        try
        {
            var settings = new SettingsService(directory.FullName);
            File.WriteAllText(Path.Combine(directory.FullName, "settings.json"), """{"continuous":true}""");
            var initial = settings.Load();
            Assert.True(initial.AutoCheckForUpdates);
            Assert.True(initial.AutoDownloadUpdates);
            Assert.Null(initial.LastUpdateCheckUtc);

            var checkedAt = new DateTimeOffset(2026, 7, 1, 20, 0, 0, TimeSpan.Zero);
            settings.Save(initial with { AutoCheckForUpdates = false, AutoDownloadUpdates = false, LastUpdateCheckUtc = checkedAt });
            var saved = settings.Load();
            Assert.False(saved.AutoCheckForUpdates);
            Assert.False(saved.AutoDownloadUpdates);
            Assert.Equal(checkedAt, saved.LastUpdateCheckUtc);
            Assert.True(saved.Continuous);
        }
        finally { directory.Delete(recursive: true); }
    }

    private sealed class Backend : IUpdateBackend
    {
        public Version? InstalledVersion { get; init; } = new(1, 0, 0);
        public bool IsPortable { get; init; }
        public Version? PendingVersion { get; private set; }
        public Version? Candidate { get; init; } = new(1, 2, 0);
        public Func<Task<Version?>>? Find { get; set; }
        public bool? Restart { get; private set; }
        public int Checks { get; private set; }
        public int Downloads { get; private set; }
        public Task<Version?> FindUpdateAsync()
        {
            Checks++;
            return Find?.Invoke() ?? Task.FromResult(Candidate);
        }
        public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken)
        {
            Downloads++;
            progress(38);
            PendingVersion = Candidate;
            return Task.CompletedTask;
        }
        public void ScheduleApply(bool restart) => Restart = restart;
    }
}

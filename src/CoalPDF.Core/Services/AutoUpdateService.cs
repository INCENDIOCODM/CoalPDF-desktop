namespace CoalPDF.Core;

public enum UpdateState { Idle, Checking, Available, Downloading, ReadyToRestart, UpToDate, Portable, Error }

public sealed record UpdateStatus(UpdateState State, Version? Version = null, int Progress = 0, string? Error = null);

public interface IAutoUpdateService
{
    UpdateStatus Status { get; }
    DateTimeOffset? LastUpdateCheckUtc { get; }
    event Action? Changed;
    Task CheckAsync(bool download, CancellationToken cancellationToken = default);
    bool ScheduleApply(bool restart);
}

public interface IUpdateBackend
{
    Version? InstalledVersion { get; }
    bool IsPortable { get; }
    Version? PendingVersion { get; }
    Task<Version?> FindUpdateAsync();
    Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken);
    void ScheduleApply(bool restart);
}

public sealed class AutoUpdateService(IUpdateBackend backend) : IAutoUpdateService
{
    private readonly SemaphoreSlim operation = new(1, 1);
    public UpdateStatus Status { get; private set; } = new(UpdateState.Idle);
    public DateTimeOffset? LastUpdateCheckUtc { get; private set; }
    public event Action? Changed;

    public async Task CheckAsync(bool download, CancellationToken cancellationToken = default)
    {
        if (!operation.Wait(0)) return;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var installed = backend.InstalledVersion;
            if (backend.IsPortable || installed is null)
            {
                Set(new(UpdateState.Portable));
                return;
            }

            var pending = backend.PendingVersion;
            if (pending > installed)
            {
                Set(new(UpdateState.ReadyToRestart, pending));
                return;
            }

            LastUpdateCheckUtc = DateTimeOffset.UtcNow;
            Set(new(UpdateState.Checking));
            var candidate = await backend.FindUpdateAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (candidate <= installed || candidate is null)
            {
                Set(new(UpdateState.UpToDate));
                return;
            }

            if (!download)
            {
                Set(new(UpdateState.Available, candidate));
                return;
            }

            Set(new(UpdateState.Downloading, candidate));
            await backend.DownloadAsync(progress =>
            {
                if (!cancellationToken.IsCancellationRequested)
                    Set(new(UpdateState.Downloading, candidate, Math.Clamp(progress, 0, 100)));
            }, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            Set(new(UpdateState.ReadyToRestart, candidate));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Set(new(UpdateState.Idle));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Set(new(UpdateState.Error, Error: ex.Message));
        }
        finally { operation.Release(); }
    }

    public bool ScheduleApply(bool restart)
    {
        if (Status.State != UpdateState.ReadyToRestart || !operation.Wait(0)) return false;
        try
        {
            if (backend.IsPortable || backend.InstalledVersion is not { } installed || !(backend.PendingVersion > installed))
                throw new InvalidOperationException("The downloaded update is no longer available.");
            backend.ScheduleApply(restart);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Set(new(UpdateState.Error, Error: ex.Message));
            return false;
        }
        finally { operation.Release(); }
    }

    private void Set(UpdateStatus status)
    {
        Status = status;
        Changed?.Invoke();
    }
}

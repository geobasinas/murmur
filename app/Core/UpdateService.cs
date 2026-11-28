using Velopack;
using Velopack.Sources;

namespace Murmur.Core;

public enum UpdateCheckState { Unavailable, Idle, Checking, Downloading, UpToDate, UpdateReady, Failed }

public class UpdateService
{
    const string RepoUrl = "https://github.com/geobasinas/murmur";
    static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(15);
    static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    readonly SemaphoreSlim _checkLock = new(1, 1);
    UpdateManager? _mgr;
    UpdateInfo? _pending;

    public UpdateInfo? Pending => _pending;
    public UpdateCheckState State { get; private set; } = UpdateCheckState.Idle;
    public DateTimeOffset? LastCheckedAt { get; private set; }
    public string? LastError { get; private set; }
    public bool IsInstalled => _mgr?.IsInstalled == true;
    public event Action? PendingChanged;
    public event Action? StateChanged;

    public void Start()
    {
        try
        {
            _mgr = new UpdateManager(new GithubSource(RepoUrl, null, false));
        }
        catch (Exception e)
        {
            SetState(UpdateCheckState.Unavailable);
            ErrorLog.Write(e);
            return;
        }
        if (!_mgr.IsInstalled)
        {
            SetState(UpdateCheckState.Unavailable);
            return; // dev / portable run
        }
        _ = Loop();
    }

    async Task Loop()
    {
        await Task.Delay(FirstCheckDelay);
        while (true)
        {
            await CheckOnce();
            await Task.Delay(CheckInterval);
        }
    }

    public async Task CheckNow() => await CheckOnce();

    async Task CheckOnce()
    {
        if (_mgr == null || !IsInstalled)
        {
            SetState(UpdateCheckState.Unavailable);
            return;
        }
        if (!await _checkLock.WaitAsync(0)) return;
        try
        {
            SetState(UpdateCheckState.Checking);
            var update = await _mgr.CheckForUpdatesAsync();
            LastCheckedAt = DateTimeOffset.Now;
            LastError = null;
            if (update == null)
            {
                SetState(_pending == null ? UpdateCheckState.UpToDate : UpdateCheckState.UpdateReady);
                return;
            }
            if (_pending != null && update.TargetFullRelease.Version == _pending.TargetFullRelease.Version)
            {
                SetState(UpdateCheckState.UpdateReady);
                return;
            }

            SetState(UpdateCheckState.Downloading);
            await _mgr.DownloadUpdatesAsync(update);
            _pending = update;
            PendingChanged?.Invoke();
            SetState(UpdateCheckState.UpdateReady);
        }
        catch (Exception e)
        {
            LastError = e.Message;
            ErrorLog.Write(e);
            SetState(UpdateCheckState.Failed);
        }
        finally
        {
            _checkLock.Release();
        }
    }

    void SetState(UpdateCheckState state)
    {
        State = state;
        StateChanged?.Invoke();
    }

    public void RestartToUpdate()
    {
        if (_pending == null) return;
        try { _mgr!.ApplyUpdatesAndRestart(_pending.TargetFullRelease); }
        catch (Exception e) { ErrorLog.Write(e); }
    }
}

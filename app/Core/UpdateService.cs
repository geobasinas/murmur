using Velopack;
using Velopack.Sources;

namespace Murmur.Core;

public class UpdateService
{
    const string RepoUrl = "https://github.com/geobasinas/murmur";
    static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(15);
    static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    UpdateManager? _mgr;
    UpdateInfo? _pending;

    public UpdateInfo? Pending => _pending;
    public event Action? PendingChanged;

    public void Start()
    {
        try
        {
            _mgr = new UpdateManager(new GithubSource(RepoUrl, null, false));
        }
        catch (Exception e)
        {
            ErrorLog.Write(e);
            return;
        }
        if (!_mgr.IsInstalled) return; // dev / portable run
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

    async Task CheckOnce()
    {
        try
        {
            var update = await _mgr!.CheckForUpdatesAsync();
            if (update == null) return;
            if (_pending != null && update.TargetFullRelease.Version == _pending.TargetFullRelease.Version) return;
            await _mgr.DownloadUpdatesAsync(update);
            _pending = update;
            PendingChanged?.Invoke();
        }
        catch (Exception e)
        {
            ErrorLog.Write(e);
        }
    }

    public void RestartToUpdate()
    {
        if (_pending == null) return;
        try { _mgr!.ApplyUpdatesAndRestart(_pending.TargetFullRelease); }
        catch (Exception e) { ErrorLog.Write(e); }
    }
}

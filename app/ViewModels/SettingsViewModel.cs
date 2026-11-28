using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Murmur.Core;
using Microsoft.Win32;

namespace Murmur.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    public AppSettings Settings { get; }
    public ConnectionStatus Connection { get; }
    readonly HistoryStore _history;
    readonly UpdateService _updates;

    public SettingsViewModel(AppSettings settings, ConnectionStatus connection, HistoryStore history, UpdateService updates)
    {
        Settings = settings;
        Connection = connection;
        _history = history;
        _updates = updates;
        _updates.StateChanged += () => Application.Current.Dispatcher.BeginInvoke(RefreshUpdateInfo);
        Connection.PropertyChanged += (_, _) => RefreshStatus();
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppSettings.Shortcut))
                OnPropertyChanged(nameof(ShortcutParts));
            else if (e.PropertyName == nameof(AppSettings.KeepHistoryDays))
                _history.Prune(settings.KeepHistoryDays);
        };
        RefreshStatus();
        RefreshUpdateInfo();
    }

    public static readonly string[] Tabs = { "General", "Worker", "Audio", "Privacy", "About" };
    public static readonly string[] Modes = { "Hold", "Toggle" };
    public static readonly string[] Themes = { "System", "Light", "Dark" };
    public static readonly string[] MaxLens = { "1 min", "5 min", "10 min" };
    public static readonly string[] KeepDays = { "7 days", "30 days", "Forever" };

    public string[] ShortcutParts => Settings.Shortcut.Parts;

    [ObservableProperty] public partial int TabIndex { get; set; }

    // ---- connection test ----
    [ObservableProperty] public partial bool Testing { get; set; }
    [ObservableProperty] public partial string StatusText { get; set; } = "Not tested";
    [ObservableProperty] public partial ConnState Dot { get; set; } = ConnState.Unknown;

    void RefreshStatus()
    {
        Dot = Connection.State;
        StatusText = Connection.State switch
        {
            ConnState.Ok => "Connected",
            ConnState.Unauthorized => "Wrong secret",
            ConnState.Unreachable => "Unreachable",
            ConnState.Failed => "Error",
            _ => "Not tested",
        };
    }

    [RelayCommand]
    async Task Test()
    {
        Testing = true;
        var minimum = Task.Delay(600);
        var r = await WorkerClient.TestAsync(Settings.Endpoint, Secret, CancellationToken.None);
        await minimum;
        Connection.Update(r);
        Testing = false;
    }

    // secret lives in CredentialStore; PasswordBox sets this via code-behind (debounced)
    public string Secret { get; set; } = CredentialStore.Get() ?? "";
    public void SaveSecret() => CredentialStore.Set(Secret);

    // ---- microphones ----
    public ObservableCollection<string> MicNames { get; } = new();
    int _micIndex;
    int _micRefreshGen;

    void ApplyMics(IReadOnlyList<MicDevice> devices)
    {
        MicNames.Clear();
        MicNames.Add("System default");
        foreach (var m in devices) MicNames.Add(m.Name);
        _micIndex = Math.Max(0, MicNames.IndexOf(Settings.MicrophoneName));
        OnPropertyChanged(nameof(MicIndex));
    }

    public async void RefreshMics()
    {
        var gen = ++_micRefreshGen;
        var cached = MicList.Cached;
        if (cached.Count > 0) ApplyMics(cached);
        else if (MicNames.Count == 0) MicNames.Add("System default");
        var fresh = await MicList.RefreshAsync();
        if (gen == _micRefreshGen &&
            !fresh.Select(d => d.Name).SequenceEqual(MicNames.Skip(1)))
            ApplyMics(fresh);
    }

    public int MicIndex
    {
        get => _micIndex;
        set
        {
            _micIndex = value;
            Settings.MicrophoneName = value > 0 && value < MicNames.Count ? MicNames[value] : "";
            OnPropertyChanged();
        }
    }

    // ---- about ----
    public string VersionText { get; } = $"v{AppVersion()}";

    [ObservableProperty] public partial string InstallText { get; set; } = "";
    [ObservableProperty] public partial string UpdateStatusText { get; set; } = "";
    [ObservableProperty] public partial string UpdateDetailText { get; set; } = "";
    [ObservableProperty] public partial string CheckUpdatesText { get; set; } = "Check";
    [ObservableProperty] public partial bool CanCheckUpdates { get; set; }
    [ObservableProperty] public partial bool HasPendingUpdate { get; set; }

    static string AppVersion()
    {
        var asm = Assembly.GetExecutingAssembly();
        var informational = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = informational?.Split('+')[0];
        if (!string.IsNullOrWhiteSpace(version)) return version;
        return asm.GetName().Version?.ToString(3) ?? "unknown";
    }

    void RefreshUpdateInfo()
    {
        var busy = _updates.State is UpdateCheckState.Checking or UpdateCheckState.Downloading;
        InstallText = _updates.IsInstalled ? "Installed copy" : "Development or portable run";
        CanCheckUpdates = _updates.IsInstalled && !busy;
        HasPendingUpdate = _updates.Pending != null;
        CheckUpdatesText = _updates.State == UpdateCheckState.Downloading ? "Downloading" : busy ? "Checking" : "Check";
        UpdateStatusText = _updates.State switch
        {
            UpdateCheckState.Unavailable => "Unavailable",
            UpdateCheckState.Idle => "Not checked yet",
            UpdateCheckState.Checking => "Checking",
            UpdateCheckState.Downloading => "Downloading",
            UpdateCheckState.UpToDate => "Up to date",
            UpdateCheckState.UpdateReady when _updates.Pending != null => $"v{_updates.Pending.TargetFullRelease.Version} ready",
            UpdateCheckState.UpdateReady => "Update ready",
            UpdateCheckState.Failed => "Check failed",
            _ => "Unknown",
        };
        UpdateDetailText = _updates.State switch
        {
            UpdateCheckState.Unavailable => "Updates work in installed copies.",
            UpdateCheckState.Idle => "Murmur checks automatically every 6 hours.",
            UpdateCheckState.Checking => "Talking to GitHub.",
            UpdateCheckState.Downloading => "The update will be ready when the download finishes.",
            UpdateCheckState.UpToDate => LastCheckedText(),
            UpdateCheckState.UpdateReady when _updates.Pending != null => $"Restart Murmur to apply v{_updates.Pending.TargetFullRelease.Version}.",
            UpdateCheckState.UpdateReady => "Restart Murmur to apply the update.",
            UpdateCheckState.Failed => FailedUpdateText(),
            _ => "",
        };
    }

    string LastCheckedText() => _updates.LastCheckedAt is { } at
        ? $"Last checked {at.LocalDateTime:g}."
        : "Murmur checks automatically every 6 hours.";

    string FailedUpdateText() => string.IsNullOrWhiteSpace(_updates.LastError)
        ? "Could not check for updates. Murmur will try again later."
        : $"Could not check for updates: {_updates.LastError}";

    [RelayCommand]
    async Task CheckUpdates() => await _updates.CheckNow();

    [RelayCommand]
    void RestartToUpdate() => _updates.RestartToUpdate();

    [RelayCommand]
    void OpenProject()
    {
        Process.Start(new ProcessStartInfo("https://github.com/geobasinas/murmur") { UseShellExecute = true });
    }

    // ---- privacy ----
    [RelayCommand]
    void OpenDataFolder()
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        Process.Start(new ProcessStartInfo("explorer.exe", AppPaths.DataDir) { UseShellExecute = true });
    }

    [RelayCommand]
    void ExportHistory()
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Text file (*.txt)|*.txt|JSON (*.json)|*.json",
            FileName = $"murmur-history-{DateTime.Now:yyyy-MM-dd}",
        };
        if (dlg.ShowDialog() == true)
        {
            try { _history.ExportTo(dlg.FileName); } catch { }
        }
    }

    public void ClearHistory() => _history.Clear();

    partial void OnTabIndexChanged(int value)
    {
        if (value == 2) RefreshMics(); // Audio tab
    }
}

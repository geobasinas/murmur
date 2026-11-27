using CommunityToolkit.Mvvm.ComponentModel;
using Murmur.Core;

namespace Murmur.ViewModels;

public partial class MainViewModel : ObservableObject
{
    readonly AppSettings _settings;
    readonly HistoryStore _history;
    readonly ConnectionStatus _conn;

    public MainViewModel(AppSettings settings, HistoryStore history, ConnectionStatus conn)
    {
        _settings = settings;
        _history = history;
        _conn = conn;
        _history.Entries.CollectionChanged += (_, _) => RefreshCounts();
        _conn.PropertyChanged += (_, _) => RefreshStatus();
        _settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(AppSettings.Shortcut) or nameof(AppSettings.Mode))
            {
                OnPropertyChanged(nameof(ShortcutParts));
                OnPropertyChanged(nameof(HoldLabel));
            }
        };
        RefreshCounts();
        RefreshStatus();
    }

    [ObservableProperty] public partial int NavIndex { get; set; }
    [ObservableProperty] public partial bool ShowOnboarding { get; set; }
    [ObservableProperty] public partial int TodayCount { get; set; }
    [ObservableProperty] public partial string TodayCountText { get; set; } = "";
    [ObservableProperty] public partial string StatusText { get; set; } = "Not tested";
    [ObservableProperty] public partial ConnState Dot { get; set; } = ConnState.Unknown;
    [ObservableProperty] public partial int SettingsTab { get; set; }

    public string[] ShortcutParts => _settings.Shortcut.Parts;
    public string HoldLabel =>
        _settings.Mode == ActivationMode.Toggle ? "Press to talk" : "Hold to talk";

    void RefreshCounts()
    {
        TodayCount = _history.Entries.Count(e => e.Timestamp.Date == DateTime.Today);
        TodayCountText = TodayCount > 0 ? TodayCount.ToString() : "";
    }

    void RefreshStatus()
    {
        Dot = _conn.State;
        StatusText = _conn.State switch
        {
            ConnState.Ok => "Connected",
            ConnState.Unauthorized or ConnState.Unreachable or ConnState.Failed
                => "Can't connect",
            _ => "Not tested",
        };
    }

    public void UpdateOnboarding()
    {
        ShowOnboarding = string.IsNullOrWhiteSpace(_settings.Endpoint) ||
                         string.IsNullOrEmpty(CredentialStore.Get());
    }
}

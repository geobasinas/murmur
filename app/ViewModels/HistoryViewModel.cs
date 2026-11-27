using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Media;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Murmur.Core;

namespace Murmur.ViewModels;

public partial class HistoryViewModel : ObservableObject
{
    readonly HistoryStore _history;
    readonly AppSettings _settings;

    readonly ConnectionStatus _conn;

    public HistoryViewModel(HistoryStore history, AppSettings settings, ConnectionStatus conn)
    {
        _history = history;
        _settings = settings;
        _conn = conn;
        _conn.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ConnectionStatus.Usage)) UpdateUsage(); };
        _history.Entries.CollectionChanged += (_, _) => Rebuild();
        Rebuild();
    }

    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial bool HasEntries { get; set; }

    [ObservableProperty] public partial int WordsToday { get; set; }
    [ObservableProperty] public partial string WordsDelta { get; set; } = "—";
    [ObservableProperty] public partial string TimeSaved { get; set; } = "0 min";
    [ObservableProperty] public partial string NeuronPct { get; set; } = "0%";
    [ObservableProperty] public partial string NeuronCount { get; set; } = "";
    [ObservableProperty] public partial bool RefreshingUsage { get; set; }

    [RelayCommand]
    async Task RefreshUsage()
    {
        RefreshingUsage = true;
        await Task.WhenAll(App.Controller.RefreshConnectionAsync(), Task.Delay(600));
        UpdateUsage();
        RefreshingUsage = false;
    }
    [ObservableProperty] public partial string NeuronDetail { get; set; } = "";

    [ObservableProperty] public partial string EmptyHint { get; set; } = "";

    public ObservableCollection<DayGroup> Groups { get; } = new();

    partial void OnSearchChanged(string value) => Rebuild();

    static string DayHeader(DateTime t)
    {
        if (t.Date == DateTime.Today) return "Today";
        if (t.Date == DateTime.Today.AddDays(-1)) return "Yesterday";
        return t.ToString("ddd, MMM d");
    }

    public void Rebuild()
    {
        var q = Search.Trim();
        var items = _history.Entries.Where(e =>
            q.Length == 0 ||
            e.Text.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            e.App.Contains(q, StringComparison.OrdinalIgnoreCase));

        Groups.Clear();
        foreach (var g in items.GroupBy(e => e.Timestamp.Date))
        {
            var grp = new DayGroup(DayHeader(g.Key));
            var i = 0;
            foreach (var e in g.OrderByDescending(x => x.Timestamp))
                grp.Entries.Add(new EntryViewModel(e, this) { ShowLine = i++ > 0 });
            Groups.Add(grp);
        }
        HasEntries = Groups.Count > 0;
        EmptyHint = $"Hold {string.Join(" + ", _settings.Shortcut.Parts)} to start.";
        if (_settings.Mode == ActivationMode.Toggle)
            EmptyHint = $"Press {string.Join(" + ", _settings.Shortcut.Parts)} to start.";

        var today = _history.Entries.Where(e => e.Timestamp.Date == DateTime.Today).ToList();
        var yest = _history.Entries.Where(e => e.Timestamp.Date == DateTime.Today.AddDays(-1)).ToList();
        WordsToday = today.Sum(e => e.Words);
        int yw = yest.Sum(e => e.Words);
        WordsDelta = yw > 0
            ? $"{(WordsToday - yw) * 100 / yw:+#;-#;0}% vs. yesterday"
            : "—";

        double mins = WordsToday / 40.0;
        TimeSaved = mins < 1 ? "<1 min"
            : mins < 60 ? $"{(int)Math.Round(mins)} min"
            : $"{(int)mins / 60} h {(int)mins % 60} min";

        UpdateUsage();
    }

    void UpdateUsage()
    {
        var u = _conn.Usage;
        var limit = u?.Limit ?? 10_000;
        if (u?.Neurons is { } real)
        {
            NeuronPct = $"{real / limit:P0}";
            NeuronCount = $"{real:N0} / {limit:N0}";
            NeuronDetail = $"{real / limit:P0} of today's free neurons · reported by your Worker";
            return;
        }
        var todayUtc = DateTime.UtcNow.Date;
        var est = _history.Entries.Where(e => e.Timestamp.ToUniversalTime().Date == todayUtc)
            .Sum(e => e.Seconds) / 60.0 * 46.63;
        NeuronPct = $"{est / limit:P0}";
        NeuronCount = $"~{est:N0} / {limit:N0}";
        NeuronDetail = u?.Error is { } err
            ? $"Estimated. Your Worker couldn't read usage: {err}"
            : "Estimated from today's recordings. Add CF_ACCOUNT_ID and CF_ANALYTICS_TOKEN to your Worker for real usage.";
    }

    internal void DeleteEntry(HistoryEntry e) => _history.Delete(e.Id);
}

public partial class DayGroup : ObservableObject
{
    public DayGroup(string header) => Header = header;
    public string Header { get; }
    public ObservableCollection<EntryViewModel> Entries { get; } = new();
}

public partial class EntryViewModel : ObservableObject
{
    public HistoryEntry Entry { get; }
    readonly HistoryViewModel _parent;

    public EntryViewModel(HistoryEntry e, HistoryViewModel parent)
    {
        Entry = e;
        _parent = parent;
        Time = e.Timestamp.ToString("HH:mm");
        var meta = new List<string>();
        if (e.App.Length > 0) meta.Add(e.App);
        meta.Add($"{(int)e.Seconds / 60}:{(int)e.Seconds % 60:D2}");
        meta.Add($"{e.Words} words");
        Meta = string.Join(" · ", meta);
        HasClip = e.AudioFile != null && File.Exists(e.AudioFile);
    }

    public string Time { get; }
    public string Meta { get; }

    bool _mouseOver, _menuOpen;
    [ObservableProperty] public partial bool Hot { get; set; }
    public bool MouseOver { set { _mouseOver = value; Hot = _mouseOver || _menuOpen; } }
    public bool MenuOpen { set { _menuOpen = value; Hot = _mouseOver || _menuOpen; } }
    public bool HasClip { get; }

    [ObservableProperty] public partial bool Expanded { get; set; }
    [ObservableProperty] public partial bool Copied { get; set; }
    [ObservableProperty] public partial bool ShowLine { get; set; }

    [RelayCommand]
    async Task Copy()
    {
        try { Clipboard.SetText(Entry.Text); } catch { return; }
        Copied = true;
        await Task.Delay(1200);
        Copied = false;
    }

    [RelayCommand]
    void ToggleExpand() => Expanded = !Expanded;

    [RelayCommand]
    void Delete() => _parent.DeleteEntry(Entry);

    [RelayCommand]
    void PlayClip()
    {
        try
        {
            if (Entry.AudioFile != null && File.Exists(Entry.AudioFile))
            {
                var p = new SoundPlayer(Entry.AudioFile);
                p.Play();
            }
        }
        catch { }
    }
}

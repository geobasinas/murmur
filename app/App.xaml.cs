using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using H.NotifyIcon;
using Murmur.Core;
using Murmur.Views;
using Velopack;

namespace Murmur;

public enum MainPage { History, Settings }

public partial class App : Application
{
    const string MutexName = @"Local\Murmur.SingleInstance";
    const string EventName = @"Local\Murmur.Show";

    Mutex? _mutex;
    bool _ownsMutex;
    KeyboardHook? _hook;
    Recorder? _recorder;
    Sounds? _sounds;
    ThemeManager? _theme;
    OverlayWindow? _overlay;
    DictationController? _controller;
    TaskbarIcon? _tray;
    MainWindow? _main;
    AppSettings? _settings;
    HistoryStore? _history;
    bool _quitting;

    ContextMenu? _trayMenu;
    MenuItem? _headerItem;
    MenuItem? _pauseItem;
    MenuItem? _updateItem;
    Separator? _updateSep;
    readonly UpdateService _updates = new();

    [STAThread]
    static void Main(string[] args)
    {
        VelopackApp.Build().SetAutoApplyOnStartup(true).Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    public static AppSettings Settings => ((App)Current)._settings!;
    public static HistoryStore History => ((App)Current)._history!;
    public static DictationController Controller => ((App)Current)._controller!;
    public static KeyboardHook Hook => ((App)Current)._hook!;
    public static ThemeManager Themes => ((App)Current)._theme!;
    public static UpdateService Updates => ((App)Current)._updates;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, ev) =>
        {
            ErrorLog.Write(ev.Exception);
            ev.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, ev) =>
        {
            ErrorLog.Write(ev.Exception);
            ev.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ev) =>
        {
            if (ev.ExceptionObject is Exception ex) ErrorLog.Write(ex);
        };

        _mutex = new Mutex(true, MutexName, out var created);
        _ownsMutex = created;
        var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        if (!created)
        {
            showEvent.Set();
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(showEvent, (_, _) =>
            Dispatcher.BeginInvoke(() => ShowMainWindow()), null, -1, false);

        _settings = AppSettings.Load();
        MicList.Warm(); // enumerate mics in the background for the Audio tab
        _history = HistoryStore.Load(_settings.KeepHistoryDays);
        _theme = new ThemeManager(_settings);
        StartupService.Apply(_settings.LaunchAtLogin);

        _hook = new KeyboardHook(Dispatcher) { Shortcut = _settings.Shortcut };
        _recorder = new Recorder(Dispatcher);
        _sounds = new Sounds(_settings);
        _overlay = new OverlayWindow();
        _controller = new DictationController(_settings, _hook, _recorder, _sounds, _overlay, _history);
        _controller.OpenSettingsRequested += () => ShowMainWindow(MainPage.Settings, 1);
        _controller.PausedChanged += _ => UpdateTrayHeader();
        _controller.Connection.PropertyChanged += (_, _) => UpdateTrayHeader();
        _settings.PropertyChanged += (_, _) => UpdateTrayHeader();

        CreateTray();

        _updates.PendingChanged += () => Dispatcher.BeginInvoke(RefreshMenu);
        _updates.Start();

        if (!e.Args.Contains("--background"))
            ShowMainWindow();
    }

    void CreateTray()
    {
        _tray = new TaskbarIcon
        {
            ToolTipText = "Murmur",
            IconSource = TrayIcon(_theme!.IsDark),
            ContextMenu = BuildMenu(),
        };
        _tray.TrayLeftMouseDown += (_, _) => ShowMainWindow();
        _tray.ForceCreate(enablesEfficiencyMode: false);
        _theme!.Changed += dark =>
        {
            _tray.IconSource = TrayIcon(dark);
            _tray.ContextMenu = BuildMenu();
        };
    }

    static BitmapImage TrayIcon(bool dark) =>
        new(new Uri($"pack://application:,,,/Assets/{(dark ? "murmur-light" : "murmur")}.ico"));

    ContextMenu BuildMenu()
    {
        var menu = new ContextMenu { Style = (Style)Resources["TrayContextMenu"] };
        MenuItem Item(string header, bool enabled = true, Action? click = null)
        {
            var mi = new MenuItem
            {
                Header = header,
                IsEnabled = enabled,
                Style = (Style)Resources["TrayMenuItem"],
            };
            if (click != null) mi.Click += (_, _) => click();
            menu.Items.Add(mi);
            return mi;
        }
        Separator Sep()
        {
            var sep = new Separator { Style = (Style)Resources["TraySeparator"] };
            menu.Items.Add(sep);
            return sep;
        }

        _headerItem = new MenuItem
        {
            Header = TrayHeaderText(),
            IsEnabled = false,
            Style = (Style)Resources["TrayMenuItem"],
        };
        menu.Items.Add(_headerItem);
        Sep();
        _updateItem = Item("", click: () => _updates.RestartToUpdate());
        _updateSep = Sep();
        Item("Dictate", click: () => _controller?.StartHandsFree());
        _pauseItem = Item("Pause 1 hour", click: () =>
        {
            if (_controller?.Paused == true) _controller.Resume();
            else _controller?.PauseFor(TimeSpan.FromHours(1));
            RefreshMenu();
        });
        Sep();
        Item("Open", click: () => ShowMainWindow());
        Item("Settings", click: () => ShowMainWindow(MainPage.Settings));
        Sep();
        Item("Quit", click: Quit);
        menu.Opened += (_, _) => RefreshMenu();
        _trayMenu = menu;
        RefreshMenu();
        return menu;
    }

    string TrayHeaderText()
    {
        if (_controller?.Paused == true) return "Paused";
        if (string.IsNullOrWhiteSpace(_settings?.Endpoint)) return "Not connected";
        var parts = string.Join(" + ", _settings!.Shortcut.Parts);
        return _controller?.Connection.State switch
        {
            ConnState.Unauthorized or ConnState.Unreachable or ConnState.Failed
                => $"Can't connect · {parts}",
            _ => $"Ready · {parts}",
        };
    }

    void RefreshMenu()
    {
        if (_headerItem != null) _headerItem.Header = TrayHeaderText();
        if (_pauseItem != null)
            _pauseItem.Header = _controller?.Paused == true ? "Resume" : "Pause 1 hour";
        var pending = _updates.Pending;
        if (_updateItem != null && _updateSep != null)
        {
            var show = pending != null;
            _updateItem.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _updateSep.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (pending != null)
                _updateItem.Header = $"Update to v{pending.TargetFullRelease.Version} · restart";
        }
    }

    void UpdateTrayHeader() => RefreshMenu();

    public void ShowMainWindow(MainPage page = MainPage.History, int settingsTab = 0)
    {
        if (_main == null)
        {
            _main = new MainWindow();
            _main.Closing += (_, ev) =>
            {
                if (!_quitting)
                {
                    ev.Cancel = true;
                    _main.Hide();
                }
            };
        }
        _main.ShowPage(page, settingsTab);
        _main.Show();
        _main.WindowState = WindowState.Normal;
        _main.Activate();
    }

    void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        _controller?.Shutdown();
        _recorder?.Dispose();
        _theme?.Dispose();
        _sounds?.Dispose();
        _tray?.Dispose();
        _main?.Close();
        try { if (_ownsMutex) _mutex?.ReleaseMutex(); } catch { }
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (!_quitting) Quit();
        base.OnExit(e);
    }
}

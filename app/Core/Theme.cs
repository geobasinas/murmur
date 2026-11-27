using System.Windows;
using Microsoft.Win32;

namespace Murmur.Core;

public sealed class ThemeManager : IDisposable
{
    const string ThemeUri = "pack://application:,,,/Themes/{0}.xaml";
    readonly AppSettings _settings;
    ResourceDictionary? _current;
    bool _dark;

    public event Action<bool>? Changed;

    public ThemeManager(AppSettings settings)
    {
        _settings = settings;
        SystemEvents.UserPreferenceChanged += OnPrefChanged;
        _settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppSettings.Theme)) Apply();
        };
        Apply();
    }

    public bool IsDark => _dark;

    ResourceDictionary? _darkDict, _lightDict;

    static ResourceDictionary Load(string name) =>
        new() { Source = new Uri(string.Format(ThemeUri, name), UriKind.Absolute) };

    static bool SystemIsDark()
    {
        try
        {
            var v = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1);
            return v is int i && i == 0;
        }
        catch { return false; }
    }

    void Apply()
    {
        var dark = _settings.Theme switch
        {
            Theme.Dark => true,
            Theme.Light => false,
            _ => SystemIsDark(),
        };
        if (_current != null && dark == _dark) return;
        _dark = dark;

        var app = Application.Current;
        if (app == null) return;
        var dict = dark ? (_darkDict ??= Load("Dark")) : (_lightDict ??= Load("Light"));
        var merged = app.Resources.MergedDictionaries;
        var i = _current == null ? -1 : merged.IndexOf(_current);
        if (i >= 0) merged[i] = dict; else merged.Add(dict);
        _current = dict;
        Changed?.Invoke(dark);
    }

    void OnPrefChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (_settings.Theme == Theme.System)
            Application.Current?.Dispatcher.BeginInvoke(Apply);
    }

    public static void ApplyWindowChrome(Window window, bool dark)
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int useDark = dark ? 1 : 0;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE,
                ref useDark, sizeof(int));
            int corner = Native.DWMWCP_ROUND;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE,
                ref corner, sizeof(int));
        }
        catch { }
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnPrefChanged;
}

using System.Windows;
using Murmur.Core;

namespace Murmur.Views;

public partial class ShortcutDialog : Window
{
    readonly KeyboardHook _hook;
    readonly HashSet<int> _held = new();
    ModifierKeys _candidateMods = ModifierKeys.None;
    int _candidateKey;
    int _maxHeld;

    public Shortcut? Result { get; private set; }

    public ShortcutDialog(KeyboardHook hook)
    {
        _hook = hook;
        InitializeComponent();
        _hook.RawKey += OnRawKey;
        Loaded += (_, _) => _hook.CaptureMode = true;
        Closed += (_, _) =>
        {
            _hook.CaptureMode = false;
            _hook.RawKey -= OnRawKey;
        };
    }

    void OnRawKey(int vk, bool down)
    {
        if (vk == 0x1B) return; // Esc is swallowed and never part of a chord
        if (down)
        {
            _held.Add(vk);
            if (_held.Count > _maxHeld)
            {
                _maxHeld = _held.Count;
                // capture candidate: modifiers + last non-modifier key
                var mods = ModifierKeys.None;
                var key = 0;
                foreach (var k in _held)
                {
                    switch (k)
                    {
                        case 0x11: mods |= ModifierKeys.Ctrl; break;
                        case 0x12: mods |= ModifierKeys.Alt; break;
                        case 0x10: mods |= ModifierKeys.Shift; break;
                        case 0x5B: mods |= ModifierKeys.Win; break;
                        default: key = k; break;
                    }
                }
                _candidateMods = mods;
                _candidateKey = key;
            }
            Refresh();
        }
        else
        {
            _held.Remove(vk);
            if (_held.Count == 0) _maxHeld = 0;
            Refresh();
        }
    }

    void Refresh()
    {
        var candidate = new Shortcut(_candidateMods, _candidateKey);
        var parts = candidate.Parts;
        var show = parts.Length > 0;
        Caps.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Waiting.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        Caps.Parts = parts;
        SaveBtn.IsEnabled = candidate.IsValid;
        // invalid hint shows once the press is finalized (all keys up)
        ErrorLine.Visibility = !candidate.IsValid &&
            (_candidateMods != ModifierKeys.None || _candidateKey != 0) &&
            _held.Count == 0
            ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnSave(object sender, RoutedEventArgs e)
    {
        var candidate = new Shortcut(_candidateMods, _candidateKey);
        if (!candidate.IsValid) return;
        Result = candidate;
        DialogResult = true;
        Close();
    }

    void OnReset(object sender, RoutedEventArgs e)
    {
        _candidateMods = Shortcut.Default.Modifiers;
        _candidateKey = Shortcut.Default.Key;
        _held.Clear();
        _maxHeld = 0;
        Refresh();
    }

    void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    void OnClose(object sender, RoutedEventArgs e) => OnCancel(sender, e);
}

using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Murmur.Core;

public sealed class KeyboardHook : IDisposable
{
    readonly Dispatcher _dispatcher;
    IntPtr _hook;
    readonly Native.LowLevelKeyboardProc _proc;

    public KeyboardHook(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _proc = HookProc;
        _hook = Native.SetWindowsHookExW(Native.WH_KEYBOARD_LL, _proc,
            Native.GetModuleHandleW(null), 0);
        if (_hook == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }

    public Shortcut Shortcut { get; set; } = Shortcut.Default;
    public bool Enabled { get; set; } = true;
    public bool SwallowEscape { get; set; }
    public bool CaptureMode { get; set; }

    public event Action? ChordDown;
    public event Action? ChordUp;
    public event Action? EscapeDown;
    public event Action? OtherKeyDown;
    public event Action<int, bool>? RawKey;

    bool _chordActive;
    bool _winSuppressed;
    readonly HashSet<int> _down = new();

    static int NormalizeVk(int vk) => vk switch
    {
        0xA2 or 0xA3 => 0x11,                      // L/R Ctrl
        0xA4 or 0xA5 => 0x12,                      // L/R Alt (VK_MENU)
        0xA0 or 0xA1 => 0x10,                      // L/R Shift
        0x5B or 0x5C => 0x5B,                      // L/R Win -> VK_LWIN
        _ => vk,
    };

    static bool IsModifier(int vk) => vk is 0x10 or 0x11 or 0x12 or 0x5B;

    static ModifierKeys ModOf(int vk) => vk switch
    {
        0x11 => ModifierKeys.Ctrl,
        0x12 => ModifierKeys.Alt,
        0x10 => ModifierKeys.Shift,
        0x5B => ModifierKeys.Win,
        _ => ModifierKeys.None,
    };

    ModifierKeys CurrentModifiers()
    {
        var m = ModifierKeys.None;
        foreach (var vk in _down) m |= ModOf(vk);
        return m;
    }

    bool ChordIsActive()
    {
        var req = Shortcut.Modifiers;
        var have = CurrentModifiers();
        if ((have & req) != req) return false;
        if ((have & ~req) != 0) return false;                       // extra modifier down
        if (Shortcut.Key != 0 && !_down.Contains(Shortcut.Key)) return false;
        return req != ModifierKeys.None || Shortcut.Key != 0;
    }

    IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var kb = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            if ((kb.flags & Native.LLKHF_INJECTED) == 0)
            {
                int msg = (int)wParam;
                bool down = msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN;
                bool up = msg is Native.WM_KEYUP or Native.WM_SYSKEYUP;
                int vk = NormalizeVk((int)kb.vkCode);
                if (down || up)
                {
                    var r = Handle(vk, down);
                    if (r) return new IntPtr(1);
                }
            }
        }
        return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    static bool PhysicallyUp(int vk)
    {
        static bool Up(int k) => (Native.GetAsyncKeyState(k) & 0x8000) == 0;
        return vk switch
        {
            0x11 => Up(0xA2) && Up(0xA3),
            0x12 => Up(0xA4) && Up(0xA5),
            0x10 => Up(0xA0) && Up(0xA1),
            0x5B => Up(0x5B) && Up(0x5C),
            _ => Up(vk),
        };
    }

    // returns true to swallow
    bool Handle(int vk, bool down)
    {
        // Prune keys whose key-up we missed (Win+L, UAC, secure desktop)
        // Swallowed keys never reach the async key state, so skip them.
        if (!CaptureMode)
            foreach (var k in _down.ToList())
            {
                if (k != vk && k != Shortcut.Key && PhysicallyUp(k)) _down.Remove(k);
            }
        if (_chordActive && !ChordIsActive())
        {
            _chordActive = false;
            _dispatcher.BeginInvoke(() => ChordUp?.Invoke());
        }

        if (CaptureMode)
        {
            if (down) _down.Add(vk); else _down.Remove(vk);
            var v = vk; var d = down;
            _dispatcher.BeginInvoke(() => RawKey?.Invoke(v, d));
            return true;
        }

        if (!Enabled || !Shortcut.IsValid)
        {
            if (down) _down.Add(vk); else _down.Remove(vk);
            _chordActive = false;
            _winSuppressed = false;
            return false;
        }

        bool wasActive = _chordActive;
        if (down) _down.Add(vk); else _down.Remove(vk);

        // Esc handling
        if (vk == Native.VK_ESCAPE)
        {
            if (SwallowEscape)
            {
                if (down) _dispatcher.BeginInvoke(() => EscapeDown?.Invoke());
                return true;
            }
            return false;
        }

        bool active = ChordIsActive();
        _chordActive = active;

        if (active && !wasActive)
        {
            _winSuppressed = false;
            if (Shortcut.Modifiers.HasFlag(ModifierKeys.Win))
                SuppressWinMenu();
            _dispatcher.BeginInvoke(() => ChordDown?.Invoke());
        }
        else if (!active && wasActive)
        {
            _dispatcher.BeginInvoke(() => ChordUp?.Invoke());
        }

        // Swallow the chord's trigger key while part of the chord
        if (Shortcut.Key != 0 && vk == Shortcut.Key)
        {
            bool inChord = active ||
                (wasActive && (Shortcut.Modifiers == ModifierKeys.None ||
                               (CurrentModifiers() & Shortcut.Modifiers) == Shortcut.Modifiers));
            if (inChord || active) return true;
        }

        // Other key pressed while chord active
        if (down && active && !IsModifier(vk) && vk != Shortcut.Key)
            _dispatcher.BeginInvoke(() => OtherKeyDown?.Invoke());

        return false;
    }

    void SuppressWinMenu()
    {
        if (_winSuppressed) return;
        _winSuppressed = true;
        var inputs = new[]
        {
            new Native.INPUT { type = Native.INPUT_KEYBOARD, u = new Native.INPUTUNION { ki = new Native.KEYBDINPUT { wVk = 0xE8 } } },
            new Native.INPUT { type = Native.INPUT_KEYBOARD, u = new Native.INPUTUNION { ki = new Native.KEYBDINPUT { wVk = 0xE8, dwFlags = Native.KEYEVENTF_KEYUP } } },
        };
        Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.INPUT>());
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            Native.UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
        GC.KeepAlive(_proc);
    }
}

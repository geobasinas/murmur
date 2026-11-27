using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace Murmur.Core;

public static class Paster
{
    static readonly string[] SnapshotFormats =
        { DataFormats.Text, DataFormats.UnicodeText, DataFormats.Rtf, DataFormats.Html, DataFormats.FileDrop, DataFormats.Bitmap };

    static void SetTextWithRetry(string text)
    {
        for (int i = 0; ; i++)
        {
            try { Clipboard.SetText(text); return; }
            catch (COMException) when (i < 9) { Thread.Sleep(30); }
        }
    }

    public static async Task PasteAsync(string text, bool paste)
    {
        if (!paste)
        {
            SetTextWithRetry(text);
            return;
        }

        // Snapshot clipboard
        var snapshot = new DataObject();
        var hadAny = false;
        try
        {
            var clip = Clipboard.GetDataObject();
            if (clip != null)
            {
                foreach (var f in SnapshotFormats)
                {
                    if (clip.GetDataPresent(f))
                    {
                        var d = clip.GetData(f);
                        if (d != null) { snapshot.SetData(f, d); hadAny = true; }
                    }
                }
            }
        }
        catch { }

        SetTextWithRetry(text);
        await Task.Delay(30);

        // Release logically-held modifiers
        var mods = new[] { (ushort)0xA2, (ushort)0xA3, (ushort)0xA0, (ushort)0xA1,
                           (ushort)0xA4, (ushort)0xA5, (ushort)0x5B, (ushort)0x5C,
                           (ushort)0x11, (ushort)0x10, (ushort)0x12 };
        var inputs = new List<Native.INPUT>();
        foreach (var vk in mods)
        {
            if ((Native.GetAsyncKeyState(vk) & 0x8000) != 0)
                inputs.Add(KeyInput(vk, true));
        }
        if (inputs.Count > 0)
            Native.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<Native.INPUT>());

        // Ctrl+V
        var seq = new[]
        {
            KeyInput(0x11, false), KeyInput(0x56, false),
            KeyInput(0x56, true), KeyInput(0x11, true),
        };
        Native.SendInput((uint)seq.Length, seq, Marshal.SizeOf<Native.INPUT>());

        await Task.Delay(400);
        try
        {
            if (hadAny) Clipboard.SetDataObject(snapshot, true);
            else Clipboard.Clear();
        }
        catch { }
    }

    static Native.INPUT KeyInput(ushort vk, bool up) => new()
    {
        type = Native.INPUT_KEYBOARD,
        u = new Native.INPUTUNION
        {
            ki = new Native.KEYBDINPUT
            {
                wVk = vk,
                dwFlags = up ? Native.KEYEVENTF_KEYUP : 0,
            },
        },
    };

    public static bool ForegroundIsElevated()
    {
        var hwnd = Native.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return false;
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0 || pid == Environment.ProcessId) return false;
        var proc = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (proc == IntPtr.Zero) return false;
        try
        {
            if (!Native.OpenProcessToken(proc, Native.TOKEN_QUERY, out var token)) return false;
            try
            {
                if (!Native.GetTokenInformation(token, Native.TokenElevation, out var elev,
                        sizeof(uint), out _)) return false;
                bool fgElevated = elev != 0;
                // are we elevated ourselves?
                var self = Process.GetCurrentProcess().Handle;
                bool selfElevated = false;
                if (Native.OpenProcessToken(self, Native.TOKEN_QUERY, out var st))
                {
                    try
                    {
                        if (Native.GetTokenInformation(st, Native.TokenElevation, out var se,
                                sizeof(uint), out _))
                            selfElevated = se != 0;
                    }
                    finally { Native.CloseHandle(st); }
                }
                return fgElevated && !selfElevated;
            }
            finally { Native.CloseHandle(token); }
        }
        finally { Native.CloseHandle(proc); }
    }

    public static string ForegroundAppName()
    {
        try
        {
            var hwnd = Native.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return "";
            Native.GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0 || pid == Environment.ProcessId) return "";
            using var p = Process.GetProcessById((int)pid);
            try
            {
                var fvi = p.MainModule?.FileVersionInfo;
                if (!string.IsNullOrWhiteSpace(fvi?.FileDescription))
                    return fvi.FileDescription;
            }
            catch { }
            return p.ProcessName;
        }
        catch { return ""; }
    }
}

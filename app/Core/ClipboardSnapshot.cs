using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Murmur.Core;

public sealed class ClipboardSnapshot
{
    const long MaxTotalBytes = 64L * 1024 * 1024;
    static readonly TimeSpan MaxCaptureTime = TimeSpan.FromMilliseconds(500);

    static readonly HashSet<uint> Skip = new() { 2, 3, 9, 14, 0x80, 0x82, 0x83, 0x8E };

    static HwndSource? _owner;
    static readonly uint CanIncludeInHistory = Native.RegisterClipboardFormatW("CanIncludeInClipboardHistory");
    static readonly uint CanUploadToCloud = Native.RegisterClipboardFormatW("CanUploadToCloudClipboard");

    readonly List<(uint Format, byte[] Data)> _items = new();

    public int Count => _items.Count;

    static IntPtr Owner => (_owner ??= new HwndSource(new HwndSourceParameters("MurmurClipboard")
    {
        ParentWindow = new IntPtr(-3),
        Width = 0,
        Height = 0,
        WindowStyle = 0,
    })).Handle;

    static bool Open()
    {
        for (int i = 0; i < 10; i++)
        {
            if (Native.OpenClipboard(Owner)) return true;
            Thread.Sleep(20);
        }
        return false;
    }

    public static ClipboardSnapshot Capture()
    {
        var snap = new ClipboardSnapshot();
        if (!Open()) return snap;
        try
        {
            var sw = Stopwatch.StartNew();
            long total = 0;
            for (uint f = Native.EnumClipboardFormats(0); f != 0; f = Native.EnumClipboardFormats(f))
            {
                if (sw.Elapsed > MaxCaptureTime) break;
                if (Skip.Contains(f) || f is >= 0x200 and <= 0x3FF) continue;
                var h = Native.GetClipboardData(f);
                if (h == IntPtr.Zero) continue;
                var size = (long)Native.GlobalSize(h).ToUInt64();
                if (size == 0 || total + size > MaxTotalBytes) continue;
                var p = Native.GlobalLock(h);
                if (p == IntPtr.Zero) continue;
                try
                {
                    var bytes = new byte[size];
                    Marshal.Copy(p, bytes, 0, (int)size);
                    snap._items.Add((f, bytes));
                    total += size;
                }
                finally { Native.GlobalUnlock(h); }
            }
        }
        finally { Native.CloseClipboard(); }
        return snap;
    }

    public void Restore()
    {
        if (!Open()) return;
        try
        {
            Native.EmptyClipboard();
            foreach (var (format, data) in _items) Set(format, data);
            if (_items.Count > 0)
            {
                Set(CanIncludeInHistory, BitConverter.GetBytes(0));
                Set(CanUploadToCloud, BitConverter.GetBytes(0));
            }
        }
        finally { Native.CloseClipboard(); }
    }

    static void Set(uint format, byte[] data)
    {
        var h = Native.GlobalAlloc(Native.GMEM_MOVEABLE, (UIntPtr)data.Length);
        if (h == IntPtr.Zero) return;
        var p = Native.GlobalLock(h);
        if (p == IntPtr.Zero) { Native.GlobalFree(h); return; }
        Marshal.Copy(data, 0, p, data.Length);
        Native.GlobalUnlock(h);
        if (Native.SetClipboardData(format, h) == IntPtr.Zero) Native.GlobalFree(h);
    }
}

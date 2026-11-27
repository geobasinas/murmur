using System.Windows.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Murmur.Core;

public record MicDevice(int Number, string Name);

/// <summary>Background-cached mic device list — enumeration (WaveIn caps +
/// MMDeviceEnumerator) is too slow for the UI thread.</summary>
public static class MicList
{
    static IReadOnlyList<MicDevice> _cached = Array.Empty<MicDevice>();
    static readonly object _lock = new();
    static Task<IReadOnlyList<MicDevice>>? _refresh;

    public static IReadOnlyList<MicDevice> Cached
    {
        get { lock (_lock) return _cached; }
    }

    public static void Warm() => _ = RefreshAsync();

    public static Task<IReadOnlyList<MicDevice>> RefreshAsync()
    {
        lock (_lock)
            return _refresh ??= Task.Run(() =>
            {
                var list = (IReadOnlyList<MicDevice>)Recorder.List();
                lock (_lock) { _cached = list; _refresh = null; }
                return list;
            });
    }
}

public sealed class Recorder : IDisposable
{
    public static readonly WaveFormat Format = new(16000, 16, 1);

    readonly Dispatcher _dispatcher;
    WaveInEvent? _waveIn;
    MemoryStream? _audio;
    bool _keepAudio = true;
    DateTime _start;

    public Recorder(Dispatcher dispatcher) => _dispatcher = dispatcher;

    public bool IsRecording => _waveIn != null;
    public TimeSpan Elapsed => IsRecording ? DateTime.UtcNow - _start : TimeSpan.Zero;

    public event Action<float>? Level;

    public static IReadOnlyList<MicDevice> List()
    {
        var names = new Dictionary<int, string>();
        for (int i = 0; i < WaveInEvent.DeviceCount; i++)
        {
            var caps = WaveInEvent.GetCapabilities(i);
            names[i] = caps.ProductName;
        }
        var full = new List<string>();
        try
        {
            using var en = new MMDeviceEnumerator();
            foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
                full.Add(d.FriendlyName);
        }
        catch { }

        var result = new List<MicDevice>();
        foreach (var (num, product) in names)
        {
            var match = full.FirstOrDefault(f => f.StartsWith(product, StringComparison.OrdinalIgnoreCase));
            result.Add(new MicDevice(num, match ?? product));
        }
        return result;
    }

    public void Start(string micName, bool keepAudio = true)
    {
        if (_waveIn != null) throw new InvalidOperationException("Already recording");
        int device = WaveInEvent.DeviceCount > 0 ? -1 : throw new NAudio.MmException(NAudio.MmResult.NoDriver, "No microphone found");
        if (micName.Length > 0)
        {
            var devices = MicList.Cached.Count > 0 ? MicList.Cached : List();
            var m = devices.FirstOrDefault(d => d.Name == micName);
            device = m?.Number ?? -1;
        }

        _keepAudio = keepAudio;
        _audio = new MemoryStream();
        _start = DateTime.UtcNow;

        var wi = new WaveInEvent
        {
            DeviceNumber = device,
            WaveFormat = Format,
            BufferMilliseconds = 50,
        };
        wi.DataAvailable += OnData;
        _waveIn = wi;
        wi.StartRecording();
    }

    void OnData(object? sender, WaveInEventArgs e)
    {
        float peak = 0;
        for (int i = 0; i + 1 < e.BytesRecorded; i += 2)
        {
            var s = (short)(e.Buffer[i] | (e.Buffer[i + 1] << 8));
            var v = Math.Abs(s / 32768f);
            if (v > peak) peak = v;
        }
        if (_keepAudio) _audio?.Write(e.Buffer, 0, e.BytesRecorded);
        _dispatcher.BeginInvoke(() => Level?.Invoke(peak));
    }

    public byte[] Stop()
    {
        var wi = _waveIn ?? throw new InvalidOperationException("Not recording");
        _waveIn = null;
        wi.StopRecording();
        wi.Dispose();
        wi.DataAvailable -= OnData;

        var pcm = _audio?.ToArray() ?? Array.Empty<byte>();
        _audio?.Dispose();
        _audio = null;

        var outMs = new MemoryStream();
        using (var w = new WaveFileWriter(new NAudio.Utils.IgnoreDisposeStream(outMs), Format))
            w.Write(pcm, 0, pcm.Length);
        return outMs.ToArray();
    }

    public void Cancel()
    {
        var wi = _waveIn;
        if (wi == null) return;
        _waveIn = null;
        wi.StopRecording();
        wi.Dispose();
        wi.DataAvailable -= OnData;
        _audio?.Dispose();
        _audio = null;
    }

    public void Dispose() => Cancel();
}

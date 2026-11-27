using System.Media;

namespace Murmur.Core;

public sealed class Sounds : IDisposable
{
    readonly SoundPlayer _start;
    readonly SoundPlayer _stop;
    readonly AppSettings _settings;

    public Sounds(AppSettings settings)
    {
        _settings = settings;
        _start = MakePlayer(MakeTone(880));
        _stop = MakePlayer(MakeTone(660));
    }

    static byte[] MakeTone(double freq)
    {
        const int rate = 16000;
        const int durationMs = 70;
        const int fade = 10;
        int n = rate * durationMs / 1000;
        int fadeN = rate * fade / 1000;
        const double vol = 0.25;
        var ms = new MemoryStream();
        var bw = new BinaryWriter(ms);
        int dataLen = n * 2;
        bw.Write("RIFF"u8);
        bw.Write(36 + dataLen);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1);          // PCM
        bw.Write((short)1);          // mono
        bw.Write(rate);
        bw.Write(rate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataLen);
        for (int i = 0; i < n; i++)
        {
            double env = Math.Min(1.0, Math.Min(i, n - 1 - i) / (double)fadeN);
            var s = Math.Sin(2 * Math.PI * freq * i / rate) * vol * env;
            bw.Write((short)(s * short.MaxValue));
        }
        bw.Flush();
        return ms.ToArray();
    }

    static SoundPlayer MakePlayer(byte[] wav)
    {
        var p = new SoundPlayer(new MemoryStream(wav));
        p.Load();
        return p;
    }

    public void Start() { if (_settings.PlaySounds) TryPlay(_start); }
    public void Stop() { if (_settings.PlaySounds) TryPlay(_stop); }

    static void TryPlay(SoundPlayer p)
    {
        try { p.Play(); } catch { }
    }

    public void Dispose()
    {
        _start.Dispose();
        _stop.Dispose();
    }
}

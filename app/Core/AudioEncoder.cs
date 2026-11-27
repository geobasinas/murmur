using NAudio.MediaFoundation;
using NAudio.Wave;

namespace Murmur.Core;

public record EncodedAudio(byte[] Data, string ContentType);

public static class AudioEncoder
{
    const int Mp3Bitrate = 24_000;
    static readonly Lazy<bool> Mp3Available = new(() =>
    {
        try
        {
            MediaFoundationApi.Startup();
            return MediaFoundationEncoder.GetOutputMediaTypes(AudioSubtypes.MFAudioFormat_MP3).Length > 0;
        }
        catch { return false; }
    });

    public static Task<EncodedAudio> ForUploadAsync(byte[] wav) => Task.Run(() => ForUpload(wav));

    static EncodedAudio ForUpload(byte[] wav)
    {
        var fallback = new EncodedAudio(wav, "audio/wav");
        if (!Mp3Available.Value) return fallback;
        var path = Path.Combine(Path.GetTempPath(), $"murmur-{Guid.NewGuid():N}.mp3");
        try
        {
            using (var reader = new WaveFileReader(new MemoryStream(wav)))
            {
                if (reader.Length == 0) return fallback;
                MediaFoundationEncoder.EncodeToMp3(reader, path, Mp3Bitrate);
            }
            var mp3 = File.ReadAllBytes(path);
            return mp3.Length > 0 ? new EncodedAudio(mp3, "audio/mpeg") : fallback;
        }
        catch (Exception e)
        {
            ErrorLog.Line($"MP3 encode failed, sending WAV: {e.Message}");
            return fallback;
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }
}

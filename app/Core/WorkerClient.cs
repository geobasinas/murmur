using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Murmur.Core;

public enum WorkerErrorKind { Unreachable, Unauthorized, NotConfigured, Failed }

public sealed class WorkerException : Exception
{
    public WorkerErrorKind Kind { get; }
    public int StatusCode { get; }
    public WorkerException(WorkerErrorKind kind, string message, int statusCode = 0)
        : base(message) { Kind = kind; StatusCode = statusCode; }
}

public record Transcript(string Text, int Words);

public record Usage(double? Neurons, int Limit, string? Error);

public abstract record TestResult
{
    public record Ok(long Milliseconds, Usage? Usage = null) : TestResult;
    public record Unauthorized() : TestResult;
    public record Unreachable(string Message) : TestResult;
    public record Failed(int StatusCode) : TestResult;
}

public static class WorkerClient
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    static void EnsureConfigured(string endpoint, string secret)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(secret))
            throw new WorkerException(WorkerErrorKind.NotConfigured, "Set up your Worker first");
    }

    public static async Task<TestResult> TestAsync(string endpoint, string secret, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
            return new TestResult.Unreachable("Empty endpoint");
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, endpoint);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            var sw = Stopwatch.StartNew();
            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            sw.Stop();
            if (resp.StatusCode == HttpStatusCode.Unauthorized) return new TestResult.Unauthorized();
            if (resp.IsSuccessStatusCode)
                return new TestResult.Ok(sw.ElapsedMilliseconds, ParseUsage(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false)));
            return new TestResult.Failed((int)resp.StatusCode);
        }
        catch (HttpRequestException e) { return new TestResult.Unreachable(e.Message); }
        catch (TaskCanceledException) { return new TestResult.Unreachable("Timed out"); }
        catch (Exception e) { return new TestResult.Unreachable(e.Message); }
    }

    static Usage? ParseUsage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            double? neurons = root.TryGetProperty("neurons", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetDouble() : null;
            string? error = root.TryGetProperty("usageError", out var e) ? e.GetString() : null;
            int limit = root.TryGetProperty("limit", out var l) && l.TryGetInt32(out var li) ? li : 10_000;
            return neurons == null && error == null ? null : new Usage(neurons, limit, error);
        }
        catch (JsonException) { return null; }
    }

    static string BuildUrl(string endpoint, bool vad)
    {
        var sep = endpoint.Contains('?') ? "&" : "?";
        return endpoint + sep + "vad=" + (vad ? "1" : "0");
    }

    public static async Task<Transcript> TranscribeAsync(
        EncodedAudio audio, string endpoint, string secret, bool vad, CancellationToken ct)
    {
        EnsureConfigured(endpoint, secret);
        var url = BuildUrl(endpoint, vad);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            req.Content = new ByteArrayContent(audio.Data);
            req.Content.Headers.ContentType = new MediaTypeHeaderValue(audio.ContentType);
            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (resp.StatusCode == HttpStatusCode.Unauthorized)
                throw new WorkerException(WorkerErrorKind.Unauthorized, "Secret rejected", 401);
            if (!resp.IsSuccessStatusCode)
                throw new WorkerException(WorkerErrorKind.Failed,
                    body.Length <= 120 ? body : body[..120], (int)resp.StatusCode);

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            string text = "";
            int words = 0;
            foreach (var p in root.EnumerateObject())
            {
                if (p.NameEquals("text") || p.NameEquals("Text")) text = p.Value.GetString() ?? "";
                else if (p.NameEquals("words") || p.NameEquals("Words"))
                    words = p.Value.ValueKind == JsonValueKind.Number ? p.Value.GetInt32() : 0;
            }
            return new Transcript(text, words);
        }
        catch (WorkerException) { throw; }
        catch (HttpRequestException e)
        {
            throw new WorkerException(WorkerErrorKind.Unreachable, e.Message);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new WorkerException(WorkerErrorKind.Unreachable, "Request timed out");
        }
    }
}

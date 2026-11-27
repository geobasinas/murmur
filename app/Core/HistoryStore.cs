using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Murmur.Core;

public record HistoryEntry(Guid Id, DateTime Timestamp, string Text, int Words,
    double Seconds, string App, string? AudioFile);

public sealed class HistoryStore
{
    public ObservableCollection<HistoryEntry> Entries { get; } = new();

    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static HistoryStore Load(int keepDays)
    {
        var store = new HistoryStore();
        try
        {
            if (File.Exists(AppPaths.HistoryFile))
            {
                var list = JsonSerializer.Deserialize<List<HistoryEntry>>(
                    File.ReadAllText(AppPaths.HistoryFile), JsonOpts);
                if (list != null)
                    foreach (var e in list.OrderByDescending(x => x.Timestamp))
                        store.Entries.Add(e);
            }
        }
        catch { }
        store.Prune(keepDays);
        return store;
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            var tmp = AppPaths.HistoryFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Entries, JsonOpts));
            File.Move(tmp, AppPaths.HistoryFile, true);
        }
        catch { }
    }

    public void Add(HistoryEntry entry, int keepDays)
    {
        Entries.Insert(0, entry);
        Prune(keepDays);
        Save();
    }

    public void Delete(Guid id)
    {
        var e = Entries.FirstOrDefault(x => x.Id == id);
        if (e == null) return;
        DeleteClip(e);
        Entries.Remove(e);
        Save();
    }

    public void Clear()
    {
        Entries.Clear();
        try
        {
            if (Directory.Exists(AppPaths.ClipsDir))
                Directory.Delete(AppPaths.ClipsDir, true);
        }
        catch { }
        Save();
    }

    public void Prune(int keepDays)
    {
        if (keepDays <= 0) return;
        var cutoff = DateTime.Now.AddDays(-keepDays);
        var stale = Entries.Where(e => e.Timestamp < cutoff).ToList();
        if (stale.Count == 0) return;
        foreach (var e in stale)
        {
            DeleteClip(e);
            Entries.Remove(e);
        }
        Save();
    }

    static void DeleteClip(HistoryEntry e)
    {
        if (e.AudioFile == null) return;
        try { File.Delete(e.AudioFile); } catch { }
    }

    public void ExportTo(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".json")
        {
            File.WriteAllText(path, JsonSerializer.Serialize(Entries, JsonOpts));
        }
        else
        {
            var lines = Entries.SelectMany(e =>
                new[] { $"{e.Timestamp:yyyy-MM-dd HH:mm} · {e.App}", e.Text, "" });
            File.WriteAllLines(path, lines);
        }
    }
}

using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Murmur.Core;

public enum ActivationMode { Hold, Toggle }
public enum Theme { System, Light, Dark }

public partial class AppSettings : ObservableObject
{
    [ObservableProperty] public partial Shortcut Shortcut { get; set; } = Shortcut.Default;
    [ObservableProperty] public partial ActivationMode Mode { get; set; } = ActivationMode.Hold;
    [ObservableProperty] public partial bool PasteIntoActiveApp { get; set; } = true;
    [ObservableProperty] public partial bool PlaySounds { get; set; } = true;
    [ObservableProperty] public partial bool LaunchAtLogin { get; set; }
    [ObservableProperty] public partial string Endpoint { get; set; } = "";
    [ObservableProperty] public partial bool TrimSilence { get; set; } = true;
    [ObservableProperty] public partial string MicrophoneName { get; set; } = "";
    [ObservableProperty] public partial int MaxRecordingMinutes { get; set; } = 5;
    [ObservableProperty] public partial int KeepHistoryDays { get; set; } = 30;
    [ObservableProperty] public partial bool SaveAudioClips { get; set; }
    [ObservableProperty] public partial bool PauseHistory { get; set; }
    [ObservableProperty] public partial Theme Theme { get; set; } = Theme.System;

    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings Load()
    {
        AppSettings? s = null;
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
                s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile), JsonOpts);
        }
        catch { }
        s ??= new AppSettings();
        s.PropertyChanged += (_, _) => s.Save();
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            var tmp = AppPaths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
            File.Move(tmp, AppPaths.SettingsFile, true);
        }
        catch { }
    }

    // Transient UI state — not persisted
    [JsonIgnore]
    [ObservableProperty] public partial bool IsPaused { get; set; }
}

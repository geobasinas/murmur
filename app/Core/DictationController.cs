using System.ComponentModel;
using System.Windows.Threading;
using Murmur.Views;

namespace Murmur.Core;

public enum DictationState { Idle, Recording, Transcribing }

public sealed class DictationController
{
    readonly AppSettings _settings;
    readonly KeyboardHook _hook;
    readonly Recorder _recorder;
    readonly Sounds _sounds;
    readonly OverlayWindow _overlay;
    readonly HistoryStore _history;
    readonly DispatcherTimer _maxTimer;

    DictationState _state = DictationState.Idle;
    bool _recordingIsHandsFree;
    DateTime _startedAt;
    DateTime _lastQuickTapAt = DateTime.MinValue;
    byte[]? _lastWav;
    TimeSpan _lastDuration;
    string _lastAppName = "";
    DispatcherTimer? _pauseTimer;

    public DictationState State => _state;
    public bool Paused { get; private set; }
    public event Action<DictationState>? StateChanged;
    public event Action<bool>? PausedChanged;
    public event Action? OpenSettingsRequested;

    public ConnectionStatus Connection { get; } = new();

    public DictationController(AppSettings settings, KeyboardHook hook, Recorder recorder,
        Sounds sounds, OverlayWindow overlay, HistoryStore history)
    {
        _settings = settings;
        _hook = hook;
        _recorder = recorder;
        _sounds = sounds;
        _overlay = overlay;
        _history = history;

        _hook.Shortcut = settings.Shortcut;
        _hook.ChordDown += OnChordDown;
        _hook.ChordUp += OnChordUp;
        _hook.EscapeDown += OnEscape;
        _hook.OtherKeyDown += OnOtherKey;

        _settings.PropertyChanged += OnSettingsChanged;
        _recorder.Level += overlay.PushLevel;
        _overlay.StopRequested += () => { if (_state == DictationState.Recording) StopAndTranscribe(); };
        _overlay.RetryRequested += Retry;
        _overlay.OpenSettingsRequested += () => OpenSettingsRequested?.Invoke();

        _usageTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        _usageTimer.Tick += (_, _) => { _usageTimer.Interval = TimeSpan.FromMinutes(2); _ = RefreshConnectionAsync(); };
        _usageTimer.Start();
        _ = RefreshConnectionAsync();

        _maxTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _maxTimer.Tick += (_, _) =>
        {
            if (_state == DictationState.Recording &&
                _recorder.Elapsed >= TimeSpan.FromMinutes(_settings.MaxRecordingMinutes))
                StopAndTranscribe();
        };
    }

    readonly DispatcherTimer _usageTimer;

    public async Task RefreshConnectionAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.Endpoint)) return;
        var r = await WorkerClient.TestAsync(_settings.Endpoint, CredentialStore.Get() ?? "", CancellationToken.None);
        Connection.Update(r);
    }

    void SetState(DictationState s)
    {
        _state = s;
        StateChanged?.Invoke(s);
    }

    void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.Shortcut))
            _hook.Shortcut = _settings.Shortcut;
        else if (e.PropertyName == nameof(AppSettings.LaunchAtLogin))
            StartupService.Apply(_settings.LaunchAtLogin);
    }

    void OnChordDown()
    {
        switch (_state)
        {
            case DictationState.Idle:
                bool handsFree = _settings.Mode == ActivationMode.Toggle ||
                                 (DateTime.UtcNow - _lastQuickTapAt) < TimeSpan.FromMilliseconds(450);
                StartRecording(handsFree);
                break;
            case DictationState.Recording:
                if (_recordingIsHandsFree) StopAndTranscribe();
                break;
        }
    }

    void OnChordUp()
    {
        if (_state != DictationState.Recording || _recordingIsHandsFree) return;
        if (_settings.Mode == ActivationMode.Toggle) return;
        var elapsed = DateTime.UtcNow - _startedAt;
        if (elapsed < TimeSpan.FromMilliseconds(300))
        {
            CancelSilently();
            _lastQuickTapAt = DateTime.UtcNow;
        }
        else
        {
            StopAndTranscribe();
        }
    }

    void OnEscape()
    {
        if (_state == DictationState.Recording) CancelSilently();
    }

    void OnOtherKey()
    {
        if (_state == DictationState.Recording && !_recordingIsHandsFree &&
            (DateTime.UtcNow - _startedAt) < TimeSpan.FromMilliseconds(500))
            CancelSilently();
    }

    void StartRecording(bool handsFree)
    {
        _lastAppName = Paster.ForegroundAppName();
        try
        {
            _recorder.Start(_settings.MicrophoneName);
        }
        catch (NAudio.MmException)
        {
            _overlay.ShowError("No microphone", null);
            return;
        }
        catch (Exception e)
        {
            _overlay.ShowError(e.Message, null);
            return;
        }
        _recordingIsHandsFree = handsFree;
        _startedAt = DateTime.UtcNow;
        _hook.SwallowEscape = true;
        _sounds.Start();
        SetState(DictationState.Recording);
        if (handsFree) _overlay.ShowHandsFree(); else _overlay.ShowListening();
        _maxTimer.Start();
    }

    async void StopAndTranscribe()
    {
        _lastDuration = _recorder.Elapsed;
        byte[] wav;
        try { wav = _recorder.Stop(); }
        catch { wav = Array.Empty<byte>(); }
        _maxTimer.Stop();
        _hook.SwallowEscape = false;
        _sounds.Stop();
        SetState(DictationState.Transcribing);
        _overlay.ShowTranscribing();
        await Transcribe(wav);
    }

    void CancelSilently()
    {
        _recorder.Cancel();
        _maxTimer.Stop();
        _hook.SwallowEscape = false;
        SetState(DictationState.Idle);
        _overlay.Hide();
    }

    async Task Transcribe(byte[] wav)
    {
        _lastWav = wav;
        try
        {
            var upload = await AudioEncoder.ForUploadAsync(wav);
            var t = await WorkerClient.TranscribeAsync(
                upload, _settings.Endpoint, CredentialStore.Get() ?? "",
                _settings.TrimSilence, CancellationToken.None);
            var text = t.Text.Trim();
            if (text.Length == 0)
            {
                _overlay.ShowError("Nothing heard", null);
                SetState(DictationState.Idle);
                return;
            }

            bool pasted = false;
            bool copiedOnly = false;
            if (_settings.PasteIntoActiveApp && Paster.ForegroundIsElevated())
            {
                await Paster.PasteAsync(text, false);
                copiedOnly = true;
                _overlay.ShowError("Admin app · copied", null);
            }
            else
            {
                await Paster.PasteAsync(text, _settings.PasteIntoActiveApp);
                pasted = _settings.PasteIntoActiveApp;
            }

            if (!copiedOnly)
                _overlay.ShowPasted(t.Words, pasted);

            if (!_settings.PauseHistory)
            {
                string? clip = null;
                var id = Guid.NewGuid();
                if (_settings.SaveAudioClips)
                {
                    try
                    {
                        Directory.CreateDirectory(AppPaths.ClipsDir);
                        clip = Path.Combine(AppPaths.ClipsDir, $"{id}.wav");
                        File.WriteAllBytes(clip, wav);
                    }
                    catch { clip = null; }
                }
                _history.Add(new HistoryEntry(id, DateTime.Now, text, t.Words,
                    _lastDuration.TotalSeconds, _lastAppName, clip),
                    _settings.KeepHistoryDays);
            }
            _usageTimer.Stop();
            _usageTimer.Interval = TimeSpan.FromSeconds(30);
            _usageTimer.Start();
            SetState(DictationState.Idle);
        }
        catch (WorkerException e)
        {
            Connection.Update(e);
            SetState(DictationState.Idle);
            switch (e.Kind)
            {
                case WorkerErrorKind.Unreachable:
                    _overlay.ShowError("Worker unreachable", "Retry"); break;
                case WorkerErrorKind.Unauthorized:
                    _overlay.ShowError("Wrong secret", "Settings"); break;
                case WorkerErrorKind.NotConfigured:
                    _overlay.ShowError("Worker not set up", "Settings"); break;
                case WorkerErrorKind.Failed:
                    _overlay.ShowError($"Worker error {e.StatusCode}", "Retry"); break;
            }
        }
        catch (Exception e)
        {
            ErrorLog.Write(e);
            SetState(DictationState.Idle);
            _overlay.ShowError("Something failed", "Retry");
        }
    }

    void Retry()
    {
        if (_lastWav == null || _state != DictationState.Idle) return;
        SetState(DictationState.Transcribing);
        _overlay.ShowTranscribing();
        _ = Transcribe(_lastWav);
    }

    public void StartHandsFree()
    {
        if (_state == DictationState.Idle) StartRecording(true);
    }

    public void PauseFor(TimeSpan duration)
    {
        Paused = true;
        _hook.Enabled = false;
        PausedChanged?.Invoke(true);
        _pauseTimer?.Stop();
        _pauseTimer = new DispatcherTimer { Interval = duration };
        _pauseTimer.Tick += (_, _) => Resume();
        _pauseTimer.Start();
    }

    public void Resume()
    {
        _pauseTimer?.Stop();
        _pauseTimer = null;
        Paused = false;
        _hook.Enabled = true;
        PausedChanged?.Invoke(false);
    }

    public void Shutdown()
    {
        _recorder.Cancel();
        _hook.Dispose();
    }
}

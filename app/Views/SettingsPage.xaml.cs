using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Murmur.Core;
using Murmur.ViewModels;
using NAudio.Wave;

namespace Murmur.Views;

public partial class SettingsPage : UserControl
{
    readonly SettingsViewModel _vm;
    readonly DispatcherTimer _secretDebounce;
    bool _autoTested;
    bool _secretShown;

    // mic level monitor
    Recorder? _monitor;
    float _level;
    readonly DispatcherTimer _levelTimer;

    public SettingsPage()
    {
        InitializeComponent();
        _vm = new SettingsViewModel(App.Settings, App.Controller.Connection, App.History, App.Updates);
        DataContext = _vm;

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.TabIndex))
            {
                if (_vm.TabIndex == 1) MaybeAutoTest();
                if (_vm.TabIndex == 2) StartMonitor(); else StopMonitor();
            }
        };

        SecretBox.Password = _vm.Secret;
        SecretBox.PasswordChanged += (_, _) => { if (!_secretShown) _vm.Secret = SecretBox.Password; QueueSave(); };
        SecretVisible.Text = _vm.Secret;
        SecretVisible.TextChanged += (_, _) => { if (_secretShown) _vm.Secret = SecretVisible.Text; QueueSave(); };

        _secretDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _secretDebounce.Tick += (_, _) => { _secretDebounce.Stop(); _vm.SaveSecret(); };


        _levelTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _levelTimer.Tick += (_, _) =>
        {
            _level *= 0.82f; // slow release between level events
            var px = Math.Min(260, _level * 260 * 1.6);
            LevelFill.Width = px;
            LevelFill.Visibility = px < 1 ? Visibility.Collapsed : Visibility.Visible;
        };

        App.Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppSettings.MicrophoneName) && _monitor != null)
            {
                StopMonitor();
                StartMonitor();
            }
        };

        IsVisibleChanged += (_, e) =>
        {
            if ((bool)e.NewValue && _vm.TabIndex == 2) StartMonitor();
            else StopMonitor();
        };
        Unloaded += (_, _) => StopMonitor();
    }

    void QueueSave() { _secretDebounce.Stop(); _secretDebounce.Start(); }

    async void MaybeAutoTest()
    {
        if (_autoTested) return;
        _autoTested = true;
        if (App.Settings.Endpoint.Length > 0 && _vm.Secret.Length > 0)
            await _vm.TestCommand.ExecuteAsync(null);
    }

    void OnEyeClick(object sender, RoutedEventArgs e)
    {
        _secretShown = !_secretShown;
        if (_secretShown)
        {
            SecretVisible.Text = SecretBox.Password;
            SecretBox.Visibility = Visibility.Collapsed;
            SecretVisible.Visibility = Visibility.Visible;
            EyeIcon.Data = (System.Windows.Media.Geometry)FindResource("IcoEyeOff");
        }
        else
        {
            SecretBox.Password = SecretVisible.Text;
            SecretVisible.Visibility = Visibility.Collapsed;
            SecretBox.Visibility = Visibility.Visible;
            EyeIcon.Data = (System.Windows.Media.Geometry)FindResource("IcoEye");
        }
    }

    void OnChangeShortcut(object sender, RoutedEventArgs e)
    {
        var dlg = new ShortcutDialog(App.Hook) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true && dlg.Result is { } s)
            App.Settings.Shortcut = s;
    }

    void OnClearHistory(object sender, RoutedEventArgs e)
    {
        var dlg = new ConfirmDialog("Clear history?",
            "Deletes all transcripts and audio.",
            "Clear") { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true) _vm.ClearHistory();
    }

    // ---- mic level monitor ----
    int _monitorGen;

    void StartMonitor()
    {
        var gen = ++_monitorGen;
        if (_monitor != null || App.Controller.State != DictationState.Idle) return;
        var disp = Dispatcher;
        var mic = App.Settings.MicrophoneName;
        Task.Run(() =>
        {
            Recorder? rec = null;
            try
            {
                rec = new Recorder(disp);
                rec.Level += l => disp.BeginInvoke(() =>
                {
                    if (l > _level) _level = l; // fast attack
                });
                rec.Start(mic, keepAudio: false);
            }
            catch { rec = null; }
            disp.BeginInvoke(() =>
            {
                if (rec != null && gen == _monitorGen)
                {
                    _monitor = rec;
                    _levelTimer.Start();
                }
                else rec?.Cancel();
            });
        });
    }

    void StopMonitor()
    {
        _monitorGen++;
        _levelTimer.Stop();
        var m = _monitor;
        _monitor = null;
        _level = 0;
        if (LevelFill != null)
        {
            LevelFill.Width = 0;
            LevelFill.Visibility = Visibility.Collapsed;
        }
        if (m != null) Task.Run(() => m.Cancel());
    }

    // ---- mic check ----
    async void OnMicTest(object sender, RoutedEventArgs e)
    {
        if (App.Controller.State != DictationState.Idle) return;
        MicTestBtn.IsEnabled = false;
        var rec = new Recorder(Dispatcher);
        byte[] wav;
        try
        {
            rec.Start(App.Settings.MicrophoneName);
            for (int i = 5; i >= 1; i--)
            {
                MicTestBtn.Content = $"{i - 1}s";
                await Task.Delay(1000);
            }
            wav = rec.Stop();
        }
        catch (Exception ex)
        {
            MicTestBtn.Content = "Test";
            MicTestBtn.IsEnabled = true;
            rec.Cancel();
            ErrorLog.Write(ex);
            return;
        }
        MicTestBtn.Content = "Playing…";
        try
        {
            using var ms = new MemoryStream(wav);
            using var reader = new WaveFileReader(ms);
            using var output = new WaveOutEvent();
            output.Init(reader);
            output.Play();
            while (output.PlaybackState == PlaybackState.Playing)
                await Task.Delay(100);
        }
        catch { }
        MicTestBtn.Content = "Test";
        MicTestBtn.IsEnabled = true;
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Murmur.Core;

namespace Murmur.Views;

public partial class OverlayWindow : Window
{
    const int BarCount = 21;
    readonly Border[] _bars = new Border[BarCount];
    readonly Queue<float> _levels = new();
    readonly DispatcherTimer _hideTimer;
    readonly DispatcherTimer _timerTick;
    DateTime _shownAt;
    bool _errorIsRetry = true;

    public event Action? StopRequested;
    public event Action? RetryRequested;
    public event Action? OpenSettingsRequested;

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInit;
        SizeChanged += (_, _) => Position();
        MouseEnter += (_, _) => _hideTimer!.Stop();
        MouseLeave += (_, _) => { if (ErrorPanel!.Visibility == Visibility.Visible) _hideTimer!.Start(); };

        for (int i = 0; i < BarCount; i++)
        {
            _bars[i] = new Border
            {
                Width = 2, Height = 3, CornerRadius = new CornerRadius(1),
                Margin = new Thickness(1, 0, 1, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            _bars[i].SetResourceReference(Border.BackgroundProperty, "PillText");
            BarsPanel.Children.Add(_bars[i]);
        }

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); FadeOut(); };
        _timerTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timerTick.Tick += (_, _) =>
        {
            var e = DateTime.UtcNow - _shownAt;
            TimerText.Text = $"{(int)e.TotalMinutes}:{e.Seconds:D2}";
        };

        StopButton.Click += (_, _) => StopRequested?.Invoke();
        ErrorAction.MouseEnter += (_, _) => ErrorActionText.TextDecorations = TextDecorations.Underline;
        ErrorAction.MouseLeave += (_, _) => ErrorActionText.TextDecorations = null;
        ErrorAction.Click += (_, _) =>
        {
            if (_errorIsRetry) RetryRequested?.Invoke();
            else OpenSettingsRequested?.Invoke();
        };
    }

    void OnSourceInit(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
        ex |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
        ex &= ~0x00040000; // WS_EX_APPWINDOW off
        // keep TOPMOST bit consistent with Topmost=true
        ex |= Native.WS_EX_TOPMOST;
        Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
    }

    void Position()
    {
        try
        {
            var fg = Native.GetForegroundWindow();
            var mon = fg != IntPtr.Zero
                ? Native.MonitorFromWindow(fg, Native.MONITOR_DEFAULTTONEAREST)
                : Native.MonitorFromWindow(new WindowInteropHelper(this).Handle,
                    Native.MONITOR_DEFAULTTONEAREST);
            var mi = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
            if (!Native.GetMonitorInfoW(mon, ref mi)) return;
            double dpi = 96;
            try
            {
                if (Native.GetDpiForMonitor(mon, Native.MDT_EFFECTIVE_DPI, out var dx, out _) == 0)
                    dpi = dx;
            }
            catch { }
            double scale = 96.0 / dpi;
            var w = mi.rcWork;
            double workLeft = w.left * scale, workTop = w.top * scale,
                   workRight = w.right * scale, workBottom = w.bottom * scale;
            Left = workLeft + (workRight - workLeft - ActualWidth) / 2;
            Top = workBottom - 48 - ActualHeight;
        }
        catch { }
    }

    void ShowState(FrameworkElement panel)
    {
        foreach (var p in new[] { RecordingPanel, TranscribingPanel, DonePanel, ErrorPanel })
            p.Visibility = p == panel ? Visibility.Visible : Visibility.Collapsed;
        StopAllAnimations();
        if (!IsVisible)
        {
            _shownAt = DateTime.UtcNow;
            Show();
            Position();
            var fade = new DoubleAnimation(1, TimeSpan.FromMilliseconds(120));
            BeginAnimation(OpacityProperty, fade);
        }
        else
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            Position();
        }
    }

    void StopAllAnimations()
    {
        RecDot.BeginAnimation(OpacityProperty, null);
        RecDot.Opacity = 1;
        ((RotateTransform)Spinner.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, null);
        _timerTick.Stop();
        _hideTimer.Stop();
    }

    public void PushLevel(float level)
    {
        _levels.Enqueue(level);
        while (_levels.Count > BarCount) _levels.Dequeue();
        var arr = _levels.ToArray();
        for (int i = 0; i < BarCount; i++)
        {
            // newest on the right; mirror around center? Simple: left-to-right chronological
            float v = i < BarCount - arr.Length ? 0 : arr[i - (BarCount - arr.Length)];
            _bars[i].Height = 3 + Math.Sqrt(v) * 15;
        }
    }

    void SetRecording(bool handsFree)
    {
        ShowState(RecordingPanel);
        LockGlyph.Visibility = handsFree ? Visibility.Visible : Visibility.Collapsed;
        StopButton.Visibility = handsFree ? Visibility.Visible : Visibility.Collapsed;
        _levels.Clear();
        foreach (var b in _bars) b.Height = 3;
        TimerText.Text = "0:00";
        _shownAt = DateTime.UtcNow;
        _timerTick.Start();

        var pulse = new DoubleAnimation(1, 0.4, TimeSpan.FromMilliseconds(800))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
        };
        RecDot.BeginAnimation(OpacityProperty, pulse);
    }

    public void ShowListening() => SetRecording(false);
    public void ShowHandsFree() => SetRecording(true);

    public void ShowTranscribing()
    {
        ShowState(TranscribingPanel);
        var rot = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(800))
        {
            RepeatBehavior = RepeatBehavior.Forever,
        };
        ((RotateTransform)Spinner.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, rot);
    }

    public void ShowPasted(int words, bool pasted)
    {
        ShowState(DonePanel);
        DoneLabel.Text = pasted ? "Pasted" : "Copied";
        DoneWords.Text = $"· {words} words";
        _hideTimer.Interval = TimeSpan.FromMilliseconds(900);
        _hideTimer.Start();
    }

    public void ShowError(string message, string? actionLabel)
    {
        ShowState(ErrorPanel);
        ErrorText.Text = message;
        _errorIsRetry = actionLabel == "Retry";
        if (actionLabel == null)
        {
            ErrorAction.Visibility = Visibility.Collapsed;
        }
        else
        {
            ErrorAction.Visibility = Visibility.Visible;
            ErrorActionText.Text = actionLabel;
        }
        _hideTimer.Interval = TimeSpan.FromMilliseconds(actionLabel == null ? 1800 : 3500);
        _hideTimer.Start();
        // don't hide while hovered — MouseEnter stops the timer
    }

    public new void Hide() => base.Hide();

    void FadeOut()
    {
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
        fade.Completed += (_, _) =>
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            base.Hide();
        };
        BeginAnimation(OpacityProperty, fade);
    }
}

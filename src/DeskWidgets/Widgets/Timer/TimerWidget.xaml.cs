using System.Diagnostics;
using System.Globalization;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.Timer;

/// <summary>Pomodoro, geri sayım ve kronometre.</summary>
public partial class TimerWidget : WidgetBase
{
    private const string Pomodoro = "pomodoro";
    private const string Countdown = "countdown";
    private const string Stopwatch_ = "stopwatch";
    private const int WorkMinutes = 25;
    private const int ShortBreakMinutes = 5;
    private const int LongBreakMinutes = 15;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Stopwatch _watch = new(); // Sistem saati değişse de şaşmaz.
    private bool _break;
    private int _completed;

    public TimerWidget()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Tick();

        StartButton.Click += (_, _) => Toggle();
        ResetButton.Click += (_, _) => Reset();
        SkipButton.Click += (_, _) => NextPhase(completed: false);
    }

    private string Mode => GetSetting("mode", Pomodoro);

    private int CountdownMinutes =>
        int.TryParse(GetSetting("minutes", "10"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) && m > 0 ? m : 10;

    private TimeSpan Target => Mode switch
    {
        Countdown => TimeSpan.FromMinutes(CountdownMinutes),
        Pomodoro => TimeSpan.FromMinutes(!_break ? WorkMinutes
            : _completed % 4 == 0 && _completed > 0 ? LongBreakMinutes : ShortBreakMinutes),
        _ => TimeSpan.Zero,
    };

    public override void OnStart()
    {
        BuildButtons();
        Render();
    }

    public override void OnStop()
    {
        _timer.Stop();
        LiveTimers.Remove(this);
    }

    private void BuildButtons()
    {
        ModePanel.Children.Clear();
        foreach (var (mode, label) in new[] { (Pomodoro, "Pomodoro"), (Countdown, "Geri sayım"), (Stopwatch_, "Kronometre") })
        {
            ModePanel.Children.Add(Chip(label, mode == Mode, () =>
            {
                SetSetting("mode", mode);
                _break = false;
                Reset();
                BuildButtons();
            }));
        }

        PresetPanel.Children.Clear();
        foreach (var minutes in new[] { 1, 5, 10, 15, 30 })
        {
            PresetPanel.Children.Add(Chip(L.F($"{minutes} dk"), minutes == CountdownMinutes, () =>
            {
                SetSetting("minutes", minutes.ToString(CultureInfo.InvariantCulture));
                Reset();
                BuildButtons();
            }));
        }

        var custom = Chip(L.T("Özel…"), false, () =>
        {
            var input = InputDialog.Show(Window.GetWindow(this), L.T("Geri sayım"), L.T("Kaç dakika? (1–999)"),
                CountdownMinutes.ToString(CultureInfo.InvariantCulture));
            if (!int.TryParse(input, out var minutes) || minutes is < 1 or > 999) return;
            SetSetting("minutes", minutes.ToString(CultureInfo.InvariantCulture));
            Reset();
            BuildButtons();
        });
        PresetPanel.Children.Add(custom);

        PresetPanel.Visibility = Mode == Countdown ? Visibility.Visible : Visibility.Collapsed;
        SkipButton.Visibility = Mode == Pomodoro ? Visibility.Visible : Visibility.Hidden;
    }

    private Button Chip(string label, bool selected, Action click)
    {
        var button = new Button
        {
            Style = (Style)FindResource("IconButton"),
            FontFamily = (FontFamily)FindResource("UiFont"),
            FontSize = 12,
            Width = double.NaN,
            Height = 26,
            Padding = new Thickness(0),
            Content = new TextBlock { Text = L.T(label), Margin = new Thickness(8, 0, 8, 0) },
        };
        if (selected) button.Background = (Brush)FindResource("SubtleFill");
        button.Click += (_, _) => click();
        return button;
    }

    private void Toggle()
    {
        Card.BorderBrush = (Brush)FindResource("CardBorder");
        if (_watch.IsRunning)
        {
            _watch.Stop();
            IslandEvents.Send("timer", L.T("Zamanlayıcı duraklatıldı"));
            _timer.Stop();
        }
        else
        {
            _watch.Start();
            IslandEvents.Send("timer", L.T("Zamanlayıcı başladı"));
            _timer.Start();
        }
        Share();
        Render();
    }

    /// <summary>Üst çubuktaki balon çalışan geri sayımı gösterir; kronometre gösterilmez.</summary>
    private void Share()
    {
        if (_watch.IsRunning && Mode != Stopwatch_)
            LiveTimers.Set(this, L.T(Mode == Countdown ? "Geri sayım" : _break ? "Mola" : "Odaklanma"), Target - _watch.Elapsed, Target);
        else LiveTimers.Remove(this);
    }

    private void Reset()
    {
        _watch.Reset();
        _timer.Stop();
        LiveTimers.Remove(this);
        Card.BorderBrush = (Brush)FindResource("CardBorder");
        Render();
    }

    private void Tick()
    {
        if (Mode != Stopwatch_ && _watch.Elapsed >= Target) Finish();
        else Render();
    }

    private void Finish()
    {
        if (Mode == Pomodoro) NextPhase(completed: true);
        else Reset();

        // Süre doldu: ses çal, kartın kenarını yak, widget gizliyse ya da altta kaldıysa öne getir.
        IslandEvents.Send("timer", L.T("Süre doldu"), 100);
        SystemSounds.Exclamation.Play();
        Card.BorderBrush = (Brush)FindResource("Accent");
        if (Window.GetWindow(this) is { } window)
        {
            window.Show();
            var topmost = window.Topmost;
            window.Topmost = true;
            window.Topmost = topmost;
        }
    }

    private void NextPhase(bool completed)
    {
        if (!_break && completed) _completed++;
        _break = !_break;
        Reset();
    }

    private void Render()
    {
        var elapsed = _watch.Elapsed;
        if (Mode == Stopwatch_)
        {
            TimeText.Text = elapsed.ToString(elapsed.TotalHours >= 1 ? @"h\:mm\:ss" : @"mm\:ss\.f", CultureInfo.InvariantCulture);
            PhaseText.Text = L.T("Kronometre");
            Progress.Visibility = Visibility.Hidden;
        }
        else
        {
            var left = Target - elapsed;
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            // Yukarı yuvarla: 00:00 yalnızca süre gerçekten bitince görünsün.
            var shown = TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds));
            TimeText.Text = $"{(int)shown.TotalMinutes:00}:{shown.Seconds:00}";
            PhaseText.Text = Mode == Countdown ? L.T("Geri sayım")
                : L.F($"{(_break ? "Mola" : "Odaklanma")}  ·  {_completed} pomodoro tamamlandı");
            Progress.Visibility = Visibility.Visible;
            Progress.Value = 100 * elapsed.TotalSeconds / Target.TotalSeconds;
        }
        StartButton.Content = _watch.IsRunning ? "" : "";
    }
}

using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeskWidgets.Widgets.NowPlaying;

/// <summary>
/// Şarkı ilerleme çubuğu: çalınan kısım dalgalı bir çizgi, kalanı düz çizgi, aradaki yuvarlak tutamak.
/// Dalga yalnızca şarkı çalarken ve çubuk görünürken akar; duraklayınca yatışır ve zamanlayıcı durur.
/// </summary>
public sealed class WaveBar : FrameworkElement
{
    private const double Amplitude = 2.8, WaveLength = 18, Thickness = 2.6, Knob = 4.6, Speed = 26; // Speed: piksel/sn
    private const double EdgeCap = 4; // Dalga tutamağa yaklaşırken sönümlensin

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private DateTime _last = DateTime.Now;
    private double _phase, _amplitude;
    private bool _playing;

    public WaveBar()
    {
        Height = 16;
        _timer.Tick += (_, _) => Step();
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(WaveBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>0–100 arası ilerleme.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Şarkı çalıyorsa dalga akar.</summary>
    public bool Playing
    {
        get => _playing;
        set
        {
            if (_playing == value) return;
            _playing = value;
            UpdateTimer();
        }
    }

    private void UpdateTimer()
    {
        bool needed = IsVisible && (_playing || _amplitude > 0.01);
        if (needed && !_timer.IsEnabled)
        {
            _last = DateTime.Now;
            _timer.Start();
        }
        else if (!needed) _timer.Stop();
    }

    private void Step()
    {
        var now = DateTime.Now;
        double seconds = Math.Min(0.2, (now - _last).TotalSeconds);
        _last = now;
        _phase += Speed * seconds;
        // Durunca dalga bir anda düzleşmesin.
        double target = _playing ? Amplitude : 0;
        _amplitude += (target - _amplitude) * Math.Min(1, seconds * 6);
        if (!_playing && _amplitude < 0.01)
        {
            _amplitude = 0;
            _timer.Stop();
        }
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size available) =>
        new(double.IsInfinity(available.Width) ? 200 : available.Width, Height);

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, mid = ActualHeight / 2;
        if (width <= Knob * 2) return;

        var accent = TryFindResource("Accent") as Brush ?? Brushes.LimeGreen;
        var rest = TryFindResource("SubtleFill") as Brush ?? new SolidColorBrush(Color.FromArgb(0x33, 255, 255, 255));
        double x = Knob + Math.Clamp(Value / 100, 0, 1) * (width - Knob * 2);

        // Kalan kısım: düz çizgi.
        dc.DrawLine(new Pen(rest, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(x, mid), new Point(width - Thickness / 2, mid));

        // Çalınan kısım: dalga. Başta ve tutamağa yakın uçlarda genlik sıfıra iner.
        var wave = new StreamGeometry();
        using (var ctx = wave.Open())
        {
            double left = Thickness / 2;
            ctx.BeginFigure(new Point(left, mid), false, false);
            for (double px = left + 1.5; px < x; px += 1.5)
            {
                double edge = Math.Min(1, Math.Min(px - left, x - px) / (WaveLength * 0.6));
                double y = mid + Math.Sin((px - _phase) * 2 * Math.PI / WaveLength) * _amplitude * Math.Max(0, edge);
                ctx.LineTo(new Point(px, y), true, true);
            }
            ctx.LineTo(new Point(x, mid), true, true);
        }
        wave.Freeze();
        dc.DrawGeometry(null, new Pen(accent, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, wave);

        dc.DrawEllipse(accent, null, new Point(x, mid), Knob, Knob);
    }
}

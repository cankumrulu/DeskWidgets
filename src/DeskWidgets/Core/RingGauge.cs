using System.Windows;
using System.Windows.Media;

namespace DeskWidgets.Core;

/// <summary>Yüzde halkası. Yalnızca değer değişince yeniden çizilir; animasyonu ve zamanlayıcısı yoktur.</summary>
public sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingGauge), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(RingGauge), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(RingGauge), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>0–100.</summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public double Thickness { get; set; } = 6;

    /// <summary>Tam sayıya yuvarlar; yazıda görünmeyen küçük değişimler yeniden çizim istemez.</summary>
    public void Set(double percent) => Value = Math.Round(Math.Clamp(percent, 0, 100));

    protected override void OnRender(DrawingContext dc)
    {
        double radius = (Math.Min(ActualWidth, ActualHeight) - Thickness) / 2;
        if (radius <= 0) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(Track, Thickness), center, radius, radius);

        double sweep = Math.Clamp(Value, 0, 100) * 3.6;
        if (sweep < .5) return;
        var pen = new Pen(Stroke, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (sweep > 359) { dc.DrawEllipse(null, pen, center, radius, radius); return; }
        Point On(double degrees) => new(center.X + radius * Math.Sin(degrees * Math.PI / 180), center.Y - radius * Math.Cos(degrees * Math.PI / 180));
        var arc = new StreamGeometry();
        using (var context = arc.Open())
        {
            context.BeginFigure(On(0), false, false);
            context.ArcTo(On(sweep), new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        dc.DrawGeometry(null, pen, arc);
    }
}

using System.Windows;
using System.Windows.Media;

namespace DeskWidgets.Widgets.Weather;

/// <summary>
/// Hacim hissi veren hava simgeleri. Yalnızca değer değişince bir kez çizilir: animasyon, efekt ve
/// bitmap kullanmaz.
/// </summary>
internal sealed class WeatherArt : FrameworkElement
{
    internal enum Kind { Clear, Partly, Cloudy, Fog, Rain, Snow, Storm }

    private readonly Kind _kind;
    private readonly bool _day;

    internal WeatherArt(int code, bool day, double size)
    {
        _kind = Of(code);
        _day = day;
        Width = Height = size;
        IsHitTestVisible = false;
    }

    internal static Kind Of(int code) => code switch
    {
        0 => Kind.Clear,
        1 or 2 => Kind.Partly,
        45 or 48 => Kind.Fog,
        >= 95 => Kind.Storm,
        >= 71 and <= 77 or 85 or 86 => Kind.Snow,
        >= 51 and <= 67 or >= 80 and <= 82 => Kind.Rain,
        _ => Kind.Cloudy,
    };

    private static Brush Vertical(string top, string bottom)
    {
        var brush = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top),
            (Color)ColorConverter.ConvertFromString(bottom), 90);
        brush.Freeze();
        return brush;
    }

    private static Brush Glow(string color)
    {
        var tint = (Color)ColorConverter.ConvertFromString(color);
        var brush = new RadialGradientBrush(tint, Color.FromArgb(0, tint.R, tint.G, tint.B));
        brush.Freeze();
        return brush;
    }

    private static readonly Brush SunFill = Vertical("#FFFFE58A", "#FFFF9F2E");
    private static readonly Brush MoonFill = Vertical("#FFFFF3C4", "#FFE3B65A");
    private static readonly Brush SunGlow = Glow("#70FFB547");
    private static readonly Brush MoonGlow = Glow("#60FFD98A");
    private static readonly Brush CloudFill = Vertical("#FFF6F9FF", "#FF8E9DB8");
    private static readonly Brush DarkCloud = Vertical("#FFB7C2D6", "#FF55617A");
    private static readonly Brush Water = Vertical("#FF8FD0FF", "#FF2F86E8");
    private static readonly Brush Ice = Vertical("#FFFFFFFF", "#FFBFDcFF");
    private static readonly Brush Bolt = Vertical("#FFFFE066", "#FFFF9A1F");

    protected override void OnRender(DrawingContext dc)
    {
        // Çizimler 100×100 birimlik bir tuval üzerinde tanımlıdır.
        dc.PushTransform(new ScaleTransform(Width / 100, Height / 100));
        bool sky = _kind is Kind.Clear or Kind.Partly;
        if (sky)
        {
            var at = _kind == Kind.Clear ? new Point(50, 50) : new Point(64, 36);
            double r = _kind == Kind.Clear ? 28 : 24;
            dc.DrawEllipse(_day ? SunGlow : MoonGlow, null, at, r * 1.75, r * 1.75);
            if (_day) dc.DrawEllipse(SunFill, null, at, r, r);
            else
                dc.DrawGeometry(MoonFill, null, new CombinedGeometry(GeometryCombineMode.Exclude,
                    new EllipseGeometry(at, r, r), new EllipseGeometry(new Point(at.X - r * .55, at.Y - r * .3), r * .92, r * .92)));
        }
        if (_kind == Kind.Partly) Cloud(dc, CloudFill, 6, 40, .82);
        else if (_kind == Kind.Cloudy)
        {
            Cloud(dc, DarkCloud, 28, 14, .66);
            Cloud(dc, CloudFill, 4, 30, .9);
        }
        else if (_kind is Kind.Rain or Kind.Snow or Kind.Storm)
        {
            Cloud(dc, _kind == Kind.Storm ? DarkCloud : CloudFill, 5, 8, .92);
            if (_kind == Kind.Storm)
                dc.DrawGeometry(Bolt, null, Geometry.Parse("M52,58 L38,80 L49,80 L43,98 L66,72 L54,72 L61,58 Z"));
            else
                for (int i = 0; i < 3; i++)
                {
                    var drop = new Point(30 + i * 20, i == 1 ? 86 : 76);
                    if (_kind == Kind.Snow) dc.DrawEllipse(Ice, null, drop, 5, 5);
                    else dc.DrawGeometry(Water, null, Geometry.Parse(FormattableString.Invariant(
                        $"M{drop.X + 3},{drop.Y - 10} C{drop.X + 2},{drop.Y - 2} {drop.X + 7},{drop.Y + 8} {drop.X - 1},{drop.Y + 8} C{drop.X - 9},{drop.Y + 8} {drop.X - 3},{drop.Y - 1} {drop.X + 3},{drop.Y - 10} Z")));
                }
        }
        else if (_kind == Kind.Fog)
        {
            Cloud(dc, CloudFill, 10, 4, .8);
            for (int i = 0; i < 3; i++)
                dc.DrawRoundedRectangle(CloudFill, null, new Rect(16 + i % 2 * 8, 66 + i * 11, 62, 6), 3, 3);
        }
        dc.Pop();
    }

    private static void Cloud(DrawingContext dc, Brush fill, double x, double y, double size)
    {
        Geometry shape = new RectangleGeometry(new Rect(4, 34, 88, 30), 15, 15);
        shape = new CombinedGeometry(GeometryCombineMode.Union, shape, new EllipseGeometry(new Point(36, 34), 22, 22));
        shape = new CombinedGeometry(GeometryCombineMode.Union, shape, new EllipseGeometry(new Point(62, 38), 17, 17));
        dc.PushTransform(new TranslateTransform(x, y));
        dc.PushTransform(new ScaleTransform(size, size));
        dc.DrawGeometry(fill, null, shape);
        dc.Pop();
        dc.Pop();
    }
}

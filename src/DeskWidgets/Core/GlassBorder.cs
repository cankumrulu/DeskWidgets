using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DeskWidgets.Core;

/// <summary>
/// İmleci izleyen hafif ışığı olan cam yüzey. Işık içeriğin altına çizilir, zamanlayıcı ve efekt kullanmaz;
/// fare üstünde değilken fırça tutmaz.
/// </summary>
internal sealed class GlassBorder : Border
{
    private RadialGradientBrush? _light;

    // Sabit fırçalar: üst sol köşede optik parlama, alt kenarda hafif iç gölge.
    private static readonly Brush Glint = Frozen(new RadialGradientBrush(Color.FromArgb(0x30, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)));
    private static readonly Brush Depth = Frozen(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0x2A, 0, 0, 0), 90));

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    internal bool Lit => _light is not null;

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (ThemeService.CursorLight && ThemeService.SurfaceStyle != "minimal" && SystemParameters.ClientAreaAnimation)
            Light(e.GetPosition(this));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        // Fırça değişince WPF yeniden çizim istemeden günceller.
        if (_light is not null) _light.Center = _light.GradientOrigin = e.GetPosition(this);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_light is null) return;
        _light = null;
        InvalidateVisual();
    }

    internal void Light(Point at)
    {
        bool tinted = ThemeService.Light || ThemeService.SurfaceStyle == "dynamic";
        var color = tinted ? ThemeService.Brush(ThemeService.AccentHex).Color : Colors.White;
        _light = new RadialGradientBrush(Color.FromArgb(tinted ? (byte)0x4A : (byte)0x2E, color.R, color.G, color.B),
            Color.FromArgb(0, color.R, color.G, color.B))
        {
            MappingMode = BrushMappingMode.Absolute, RadiusX = 90, RadiusY = 70, Center = at, GradientOrigin = at,
        };
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double radius = Math.Min(CornerRadius.TopLeft, Math.Min(ActualWidth, ActualHeight) / 2);
        if (ThemeService.SurfaceStyle != "minimal" && ActualWidth > 8 && ActualHeight > 8)
        {
            var inner = new Rect(1, 1, ActualWidth - 2, ActualHeight - 2);
            dc.PushClip(new RectangleGeometry(inner, Math.Max(0, radius - 1), Math.Max(0, radius - 1)));
            double depth = Math.Min(14, ActualHeight * .3);
            dc.DrawRectangle(Depth, null, new Rect(0, ActualHeight - depth, ActualWidth, depth));
            dc.DrawEllipse(Glint, null, new Point(Math.Max(radius, 14), 1), Math.Min(54, ActualWidth * .3), Math.Min(11, ActualHeight * .28));
            dc.Pop();
        }
        if (_light is not null) dc.DrawRoundedRectangle(_light, null, new Rect(RenderSize), radius, radius);
    }
}

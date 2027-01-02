using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskWidgets.Core;

internal static class Glass
{
    /// <summary>Kullanıcının seçtiği ışık gücü; 1 temanın kendi değeri.</summary>
    internal static double Shine = 1;

    /// <summary>Her stil aynı sayıda durak üretir; böylece stiller arasında renk geçişi yapılabilir.</summary>
    internal static LinearGradientBrush Surface(Color c, string style = "glass", Color accent = default, bool widget = false)
    {
        if (style == "dynamic") c = Mix(c, accent, .14);
        bool flat = style == "minimal";
        // Hazır temalarda ışık daha kısıktır; kullanıcının renkli camı eski parlaklığını korur.
        double gain = (ThemeService.Presets.ContainsKey(style) ? .55 : 1) * Shine;
        Color Lift(int n) => flat ? c : Color.FromArgb(c.A, (byte)Math.Min(255,c.R+n*gain),
            (byte)Math.Min(255,c.G+(n+2)*gain), (byte)Math.Min(255,c.B+(n+9)*gain));
        var brush = new LinearGradientBrush(new GradientStopCollection
        {
            new(Lift(widget ? 34 : 48),0), new(Lift(widget ? 12 : 16),.12), new(Lift(6),.42), new(c,.75), new(Lift(widget ? 12 : 21),1)
        }, 90);
        brush.Freeze();
        return brush;
    }

    /// <summary>Saydamlığı koruyarak iki rengi karıştırır.</summary>
    internal static Color Mix(Color from, Color to, double amount) => Color.FromArgb(from.A,
        (byte)Math.Round(from.R + (to.R - from.R) * amount), (byte)Math.Round(from.G + (to.G - from.G) * amount),
        (byte)Math.Round(from.B + (to.B - from.B) * amount));

    internal static LinearGradientBrush Rim(bool light, string style = "glass", Color accent = default)
    {
        // Üst-sol aydınlık, orta sönük, alt kenarda ince bir yansıma: her kenar aynı parlaklıkta olmaz.
        Color top = Color.FromArgb(style == "frost" ? (byte)200 : (byte)112,255,255,255);
        Color middle = light ? Color.FromArgb(46,30,40,65) : Color.FromArgb(26,196,218,255);
        Color bottom = light ? Color.FromArgb(70,52,65,100) : Color.FromArgb(52,208,222,255);
        if (style == "minimal")
            top = middle = bottom = light ? Color.FromArgb(48,0,0,0) : Color.FromArgb(38,255,255,255);
        else if (style == "dynamic")
        {
            middle = Color.FromArgb(70,accent.R,accent.G,accent.B);
            bottom = Color.FromArgb(175,accent.R,accent.G,accent.B);
        }
        var brush = new LinearGradientBrush(new GradientStopCollection
        {
            new(top,0), new(middle,.48), new(bottom,1)
        },new Point(0,0),new Point(.28,1));
        brush.Freeze();
        return brush;
    }

    internal static Border Capsule(UIElement child)
    {
        var shell = new GlassBorder { Child = child, CornerRadius = new CornerRadius(18),
            Padding = new Thickness(6,0,6,0), BorderThickness = new Thickness(1) };
        shell.SetResourceReference(Border.BackgroundProperty, "GlassSurface");
        shell.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        return shell;
    }

    // Sample the small, already decoded Dock icon only once per slot.
    internal static Color? IconColor(BitmapSource icon)
    {
        if (icon.Format != PixelFormats.Pbgra32 && icon.Format != PixelFormats.Bgra32) return null;
        int w = icon.PixelWidth, h = icon.PixelHeight;
        if (w > 512 || h > 512) return null;
        var pixels = System.Buffers.ArrayPool<byte>.Shared.Rent(w*h*4);
        try
        {
            icon.CopyPixels(pixels,w*4,0);
            long red=0, green=0, blue=0, total=0;
            for (int i=0;i<w*h*4;i+=4)
            {
                if (pixels[i+3]<210) continue;
                int b=pixels[i], g=pixels[i+1], r=pixels[i+2];
                int spread=Math.Max(r,Math.Max(g,b))-Math.Min(r,Math.Min(g,b));
                if (spread<38) continue;
                int weight=spread*spread;
                total+=weight; red+=r*weight; green+=g*weight; blue+=b*weight;
            }
            if(total==0) return null;
            double scale=245d/Math.Max(red,Math.Max(green,blue));
            return Color.FromRgb((byte)Math.Max(48,red*scale),(byte)Math.Max(48,green*scale),(byte)Math.Max(48,blue*scale));
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(pixels); }
    }
}

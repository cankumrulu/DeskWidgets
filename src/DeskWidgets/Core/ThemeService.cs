using System.Windows;
using System.Windows.Media;

namespace DeskWidgets.Core;

public sealed record ThemeColor(string NameText, string Hex)
{
    public string Name => NameText == "Açık" ? L.T(NameText, "Theme") : L.T(NameText);
}

/// <summary>
/// Vurgu rengini ve kart zeminini değiştirir. Stiller bu fırçaları DynamicResource ile
/// kullandığı için açık widget'lar anında güncellenir.
/// </summary>
public static class ThemeService
{
    public static readonly ThemeColor[] Accents =
    {
        new("Yeşil", "#1DB954"), new("Mavi", "#3B9EFF"), new("Mor", "#A970FF"),
        new("Pembe", "#FF5C9D"), new("Turuncu", "#FF9F43"), new("Kırmızı", "#FF5252"),
        new("Turkuaz", "#17C3B2"), new("Sarı", "#FFD23F"), new("Gri", "#A0A6B1"),
    };

    public static readonly ThemeColor[] Cards =
    {
        new("Koyu", "#D91C1C22"), new("Siyah", "#F2050507"), new("Gece mavisi", "#E0141C33"), new("Cam", "#99101014"),
        new("Mor gece", "#E01E1433"), new("Orman", "#E0102418"), new("Bordo", "#E0281014"),
        new("Açık", "#F2F1F2F5"), new("Beyaz", "#FAFFFFFF"), new("Krem", "#F5F7F1E6"),
    };

    /// <summary>Kart zemini açık renkse yazılar ve dolgular koyuya döner.</summary>
    public static bool Light { get; private set; }

    public static bool IsLight(string hex)
    {
        var color = Brush(hex, Cards[0].Hex).Color;
        return color.A >= 0x60 && Luminance(color) > 0.6;
    }

    private static double Luminance(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;

    /// <summary>Ana yazı rengi (temaya göre beyaz ya da koyu).</summary>
    public static SolidColorBrush Ink => Light ? InkDark : Brushes.White;
    private static readonly SolidColorBrush InkDark = Brush("#FF17171C");

    /// <summary>Koyu temaya göre yazılmış bir rengin o anki temadaki karşılığı.</summary>
    public static SolidColorBrush Tone(string hex) => Light ? Brush(Lighten(hex)) : Brush(hex);

    /// <summary>Beyaz katmanlar siyaha, koyu zeminler açığa döner; vurgu renkleri ve karartmalar aynı kalır.</summary>
    public static string Lighten(string hex)
    {
        var c = Brush(hex).Color;
        if (c is { R: 255, G: 255, B: 255 }) return c.A == 255 ? "#FF17171C" : $"#{c.A:X2}000000";
        if (c.A < 0x80 || Luminance(c) > 0.3) return $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
        return Luminance(c) < 0.11 ? $"#{c.A:X2}F4F4F6" : Luminance(c) < 0.2 ? $"#{c.A:X2}E9E9EE" : $"#{c.A:X2}C9C9D1";
    }

    public static void Apply(AppSettings settings)
    {
        Light = IsLight(settings.CardColor);
        var resources = Application.Current.Resources;
        foreach (var (key, dark) in new[]
                 {
                     ("TextPrimary", "#FFFFFFFF"), ("TextSecondary", "#B3FFFFFF"), ("SubtleFill", "#1FFFFFFF"), ("CardBorder", "#26FFFFFF"),
                     ("Ink14", "#14FFFFFF"), ("Ink1F", "#1FFFFFFF"), ("Ink33", "#33FFFFFF"), ("Ink40", "#40FFFFFF"), ("Ink80", "#80FFFFFF"),
                     ("PopupBackground", "#F5202027"),
                 })
            resources[key] = Tone(dark);
        // Vurgu rengiyle dolu düğmelerin yazısı: koyu vurguda açık temada da beyaz kalır.
        resources["OnAccent"] = Light && Luminance(Brush(settings.Accent, Accents[0].Hex).Color) > 0.6 ? InkDark : Brushes.White;
        Application.Current.Resources["Accent"] = Brush(settings.Accent, Accents[0].Hex);
        Application.Current.Resources["CardBackground"] = Brush(settings.CardColor, Cards[0].Hex);
        Application.Current.Resources["BarBackground"] = Brush(BarHex(settings), Cards[0].Hex);
        Application.Current.Resources["CardRadius"] = new CornerRadius(Math.Clamp(settings.CardRadius, 0, 32));
        Application.Current.Resources["UiFont"] = Font(settings.FontName);
    }

    public static readonly ThemeColor[] Fonts =
    {
        new("Segoe (varsayılan)", ""), new("Bahnschrift", "Bahnschrift"), new("Trebuchet", "Trebuchet MS"),
        new("Georgia", "Georgia"), new("Consolas", "Consolas"),
    };

    public static FontFamily Font(string name) =>
        new(string.IsNullOrWhiteSpace(name) ? "Segoe UI Variable Display, Segoe UI" : name + ", Segoe UI");

    /// <summary>Üst çubuk ve Dock zemininin renk kodu.</summary>
    public static string BarHex(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.BarColor)) return settings.CardColor;
        bool light = IsLight(settings.CardColor);
        // Çubuktaki yazı rengi temayı izler; temaya ters bir zemin seçiliyse kart rengi kullanılır.
        if (settings.BarColor != "accent") return IsLight(settings.BarColor) == light ? settings.BarColor : settings.CardColor;
        // Vurgu rengi: beyaz yazı okunsun diye koyulaştırılır.
        var color = Brush(settings.Accent, Accents[0].Hex).Color;
        if (light) return $"#F2{(int)(255 - (255 - color.R) * 0.25):X2}{(int)(255 - (255 - color.G) * 0.25):X2}{(int)(255 - (255 - color.B) * 0.25):X2}";
        return $"#E6{(int)(color.R * 0.45):X2}{(int)(color.G * 0.45):X2}{(int)(color.B * 0.45):X2}";
    }

    public static SolidColorBrush Brush(string hex, string fallback = "#1DB954")
    {
        Color color;
        try
        {
            color = (Color)ColorConverter.ConvertFromString(hex);
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException or NullReferenceException)
        {
            color = (Color)ColorConverter.ConvertFromString(fallback);
        }
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

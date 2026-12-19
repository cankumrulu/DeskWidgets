using System.Windows;
using System.Windows.Media;

namespace DeskWidgets.Core;

public sealed record ThemeColor(string Name, string Hex);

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
    };

    public static void Apply(AppSettings settings)
    {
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
        if (settings.BarColor != "accent") return settings.BarColor;
        // Vurgu rengi: beyaz yazı okunsun diye koyulaştırılır.
        var color = Brush(settings.Accent, Accents[0].Hex).Color;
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

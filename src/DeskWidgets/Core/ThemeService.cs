using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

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
    // Frozen brushes can be shared across dispatchers. Bound custom picker colours.
    private static readonly Dictionary<string, SolidColorBrush> Palette = new(StringComparer.Ordinal);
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

    /// <summary>
    /// Hazır görünümler: seçiliyken kendi zemin ve vurgu rengini kullanır, kayıtlı renklere dokunmaz.
    /// Başka bir stile dönünce kullanıcının renkleri geri gelir.
    /// </summary>
    internal static readonly Dictionary<string, (string Card, string Accent)> Presets = new(StringComparer.Ordinal)
    {
        ["crystal-obsidian"] = ("#B8101722", "#55F5BD"),
        ["crystal"] = ("#8C192334", "#7FD8FF"),
        ["obsidian"] = ("#E60D1119", "#55F5BD"),
        ["frost"] = ("#D9E9EEF6", "#1F7AE0"),
    };

    /// <summary>Kart zemini açık renkse yazılar ve dolgular koyuya döner.</summary>
    public static bool Light { get; private set; }

    /// <summary>O an uygulanan görünüm; ton ya da duvar kâğıdı paleti kayıtlı renklerden farklı olabilir.</summary>
    public static string CardHex { get; private set; } = "#D91C1C22";
    public static string AccentHex { get; private set; } = "#1DB954";
    public static string SurfaceStyle { get; private set; } = "glass";
    public static bool CursorLight { get; private set; } = true;
    private static bool _applied;

    /// <summary>Otomatik kontrast: beyaz yazı 3:1 oranının altına düşen zeminler açık sayılır.</summary>
    public static bool IsLight(string hex)
    {
        var color = Brush(hex, Cards[0].Hex).Color;
        return color.A >= 0x60 && Contrast(color, Colors.White) < 3;
    }

    /// <summary>WCAG karşıtlık oranı (1–21); saydamlık yok sayılır.</summary>
    internal static double Contrast(Color a, Color b)
    {
        static double Channel(byte value)
        {
            double v = value / 255d;
            return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
        }
        static double Relative(Color c) => .2126 * Channel(c.R) + .7152 * Channel(c.G) + .0722 * Channel(c.B);
        double first = Relative(a), second = Relative(b);
        return (Math.Max(first, second) + .05) / (Math.Min(first, second) + .05);
    }

    /// <summary>Zeminde seçilebilecek kadar (3:1) açılır ya da koyulaşır.</summary>
    internal static Color Readable(Color color, Color background)
    {
        var target = Contrast(background, Colors.White) >= 3 ? Colors.White : Colors.Black;
        var result = color;
        for (int i = 1; i <= 20 && Contrast(result, background) < 3; i++) result = Glass.Mix(color, target, i / 20d);
        return result;
    }

    /// <summary>Ton ve duvar kâğıdı paletini kayıtlı renklerin üstüne uygular; ayarları değiştirmez.</summary>
    internal static (string Card, string Accent) Resolve(AppSettings settings, WallpaperColors? wall)
    {
        var (ownCard, ownAccent) = Presets.TryGetValue(settings.ThemeStyle, out var preset)
            ? preset : (settings.CardColor, settings.Accent);
        var stored = Brush(ownCard, Cards[0].Hex).Color;
        bool storedLight = IsLight(ownCard);
        bool light = settings.ThemeTone switch
        {
            "light" => true,
            "dark" => false,
            "clear" when wall is not null => Contrast(wall.Average, Colors.White) < 3,
            _ => storedLight,
        };
        // Kayıtlı kart rengi istenen tona uyuyorsa kullanıcının rengi kalır.
        var card = light == storedLight ? stored : Brush(light ? "#F2F1F2F5" : "#D91C1C22").Color;
        var palette = settings.WallpaperPalette ? wall : null;
        if (palette?.Vivid is { } hue)
        {
            var tint = light ? Glass.Mix(Colors.White, hue, .09) : Glass.Mix(Color.FromRgb(0x12, 0x12, 0x16), hue, .17);
            card = Color.FromArgb(card.A, tint.R, tint.G, tint.B);
        }
        if (settings.ThemeTone == "clear") card.A = light ? (byte)0x99 : (byte)0x73;
        string cardHex = $"#{card.A:X2}{card.R:X2}{card.G:X2}{card.B:X2}";
        string accent = ownAccent;
        if (palette?.Vivid is { } vivid)
        {
            var readable = Readable(vivid, card);
            accent = $"#{readable.R:X2}{readable.G:X2}{readable.B:X2}";
        }
        return (cardHex, accent);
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
        var (cardHex, accentHex) = Resolve(settings, WallpaperPalette.Current);
        if (settings.GlassOpacity > 0)
        {
            // Yazı okunur kalsın diye alt sınır var.
            var glass = Brush(cardHex, Cards[0].Hex).Color;
            cardHex = $"#{(byte)(Math.Clamp(settings.GlassOpacity, 35, 100) * 255 / 100):X2}{glass.R:X2}{glass.G:X2}{glass.B:X2}";
        }
        Glass.Shine = Math.Clamp(settings.GlassShine, 0, 200) / 100d;
        CardHex = cardHex;
        AccentHex = accentHex;
        SurfaceStyle = settings.ThemeStyle;
        CursorLight = settings.CursorLight;
        Light = IsLight(cardHex);
        var resources = Application.Current.Resources;
        foreach (var (key, dark) in new[]
                 {
                     ("TextPrimary", "#FFFFFFFF"), ("TextSecondary", "#B3FFFFFF"), ("SubtleFill", "#1FFFFFFF"), ("CardBorder", "#26FFFFFF"),
                     ("Ink14", "#14FFFFFF"), ("Ink1F", "#1FFFFFFF"), ("Ink33", "#33FFFFFF"), ("Ink40", "#40FFFFFF"), ("Ink80", "#80FFFFFF"),
                     ("PopupBackground", "#F5202027"),
                 })
            resources[key] = Tone(dark);
        var accent = Brush(accentHex, Accents[0].Hex);
        var card = Brush(cardHex, Cards[0].Hex);
        var bar = Brush(BarHex(cardHex, accentHex, settings.BarColor), Cards[0].Hex);
        // Vurgu rengiyle dolu düğmelerin yazısı: koyu vurguda beyaz kalır, beyazın okunmadığı vurguda koyulaşır.
        resources["OnAccent"] = (Light ? Luminance(accent.Color) > 0.6 : Contrast(accent.Color, Colors.White) < 2)
            ? InkDark : Brushes.White;
        var popup = card.Color;
        popup.A = 255; // Arkada bulanıklık yok; saydam olursa alttaki widget yazıları karışır.
        bool animate = _applied && SystemParameters.ClientAreaAnimation;
        _applied = true;
        Fade(resources, "Accent", accent, animate);
        resources["AccentSoft"] = new SolidColorBrush(Color.FromArgb((byte)(Light ? 0x2E : 0x3D), accent.Color.R, accent.Color.G, accent.Color.B));
        Fade(resources, "CardBackground", card, animate);
        Fade(resources, "BarBackground", bar, animate);
        Fade(resources, "GlassSurface", Glass.Surface(bar.Color, SurfaceStyle, accent.Color), animate);
        Fade(resources, "GlassRim", Glass.Rim(Light, SurfaceStyle, accent.Color), animate);
        Fade(resources, "GlassPopup", Glass.Surface(popup, SurfaceStyle, accent.Color), animate);
        Fade(resources, "GlassCard", Glass.Surface(card.Color, SurfaceStyle, accent.Color, widget:true), animate);
        var line = Light ? Colors.Black : Colors.White;
        var clear = Color.FromArgb(0, line.R, line.G, line.B);
        var divider = new LinearGradientBrush(new GradientStopCollection
            { new(clear, .18), new(Color.FromArgb(52, line.R, line.G, line.B), .5), new(clear, .82) }, 90);
        divider.Freeze();
        resources["GlassDivider"] = divider;
        resources["CardRadius"] = new CornerRadius(Math.Clamp(settings.CardRadius, 0, 32));
        resources["UiFont"] = Font(settings.FontName);
    }

    private static readonly Duration FadeTime = new(TimeSpan.FromMilliseconds(420));

    /// <summary>
    /// Rengi yumuşak geçişle değiştirir. Geçiş bitince donuk fırça geri konur; böylece boşta animasyon
    /// ya da değiştirilebilir fırça kalmaz.
    /// </summary>
    private static void Fade(ResourceDictionary resources, string key, System.Windows.Media.Brush target, bool animate)
    {
        var old = resources.Contains(key) ? resources[key] : null;
        if (animate && old is SolidColorBrush from && target is SolidColorBrush to && from.Color != to.Color)
        {
            var moving = new SolidColorBrush(to.Color);
            var animation = new ColorAnimation(from.Color, to.Color, FadeTime) { FillBehavior = FillBehavior.Stop };
            animation.Completed += (_, _) => { if (ReferenceEquals(resources[key], moving)) resources[key] = to; };
            // Kaynağa eklenen fırça dondurulabilir; animasyon önce başlatılır.
            moving.BeginAnimation(SolidColorBrush.ColorProperty, animation);
            resources[key] = moving;
        }
        else if (animate && old is LinearGradientBrush before && target is LinearGradientBrush after
                 && before.GradientStops.Count == after.GradientStops.Count
                 && !before.GradientStops.Select(s => s.Color).SequenceEqual(after.GradientStops.Select(s => s.Color)))
        {
            var moving = after.Clone();
            for (int i = 0; i < moving.GradientStops.Count; i++)
            {
                var animation = new ColorAnimation(before.GradientStops[i].Color, after.GradientStops[i].Color, FadeTime)
                    { FillBehavior = FillBehavior.Stop };
                if (i == 0) animation.Completed += (_, _) => { if (ReferenceEquals(resources[key], moving)) resources[key] = after; };
                moving.GradientStops[i].BeginAnimation(GradientStop.ColorProperty, animation);
            }
            resources[key] = moving;
        }
        else resources[key] = target;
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
        var (card, accent) = Resolve(settings, WallpaperPalette.Current);
        return BarHex(card, accent, settings.BarColor);
    }

    private static string BarHex(string card, string accent, string bar)
    {
        if (string.IsNullOrWhiteSpace(bar)) return card;
        bool light = IsLight(card);
        // Çubuktaki yazı rengi temayı izler; temaya ters bir zemin seçiliyse kart rengi kullanılır.
        if (bar != "accent") return IsLight(bar) == light ? bar : card;
        // Vurgu rengi: beyaz yazı okunsun diye koyulaştırılır.
        var color = Brush(accent, Accents[0].Hex).Color;
        if (light) return $"#F2{(int)(255 - (255 - color.R) * 0.25):X2}{(int)(255 - (255 - color.G) * 0.25):X2}{(int)(255 - (255 - color.B) * 0.25):X2}";
        return $"#E6{(int)(color.R * 0.45):X2}{(int)(color.G * 0.45):X2}{(int)(color.B * 0.45):X2}";
    }

    public static SolidColorBrush Brush(string hex, string fallback = "#1DB954")
    {
        if (hex is { Length: <= 9 } && hex.StartsWith('#'))
            lock (Palette)
                if (Palette.TryGetValue(hex, out var cached)) return cached;
        Color color;
        try
        {
            color = (Color)ColorConverter.ConvertFromString(hex);
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException or NullReferenceException)
        {
            color = (Color)ColorConverter.ConvertFromString(fallback);
            hex = fallback;
        }
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        if (hex is { Length: <= 9 } && hex.StartsWith('#'))
            lock (Palette)
            {
                if (Palette.Count >= 256) Palette.Clear();
                Palette[hex] = brush;
            }
        return brush;
    }
}

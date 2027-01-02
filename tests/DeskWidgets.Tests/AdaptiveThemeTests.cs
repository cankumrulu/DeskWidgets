using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskWidgets.Core;

internal static class AdaptiveThemeTests
{
    internal static void Run(Action<string, bool, string> verify)
    {
        void Check(string name, bool ok) => verify("Uyarlanan tema: " + name, ok, "");

        var defaults = new AppSettings();
        Check("seçenek yokken kayıtlı renkler aynen kullanılır",
            ThemeService.Resolve(defaults, null) == (defaults.CardColor, defaults.Accent));
        var wall = new WallpaperColors(Color.FromRgb(30, 40, 90), Color.FromRgb(40, 60, 235));
        Check("palet kapalıyken duvar kâğıdı rengi karışmaz",
            ThemeService.Resolve(defaults, wall) == (defaults.CardColor, defaults.Accent));

        var adaptive = new AppSettings { WallpaperPalette = true, Accent = "#FF123456", CardColor = "#E0281014" };
        var (card, accent) = ThemeService.Resolve(adaptive, wall);
        Check("palet vurgu ve zemini değiştirir, saydamlığı ve kayıtlı renkleri korur",
            card != adaptive.CardColor && card.StartsWith("#E0") && accent != adaptive.Accent
            && adaptive.Accent == "#FF123456" && adaptive.CardColor == "#E0281014");
        Check("palet vurgusu zeminde okunur (3:1)",
            ThemeService.Contrast(ThemeService.Brush(accent).Color, ThemeService.Brush(card).Color) >= 3);
        var gray = ThemeService.Resolve(adaptive, new WallpaperColors(Colors.Gray, null));
        Check("gri duvar kâğıdında kullanıcı renkleri kalır", gray == (adaptive.CardColor, adaptive.Accent));

        var light = ThemeService.Resolve(new AppSettings { ThemeTone = "light" }, null).Card;
        var clear = ThemeService.Resolve(new AppSettings { ThemeTone = "clear" }, null).Card;
        var brightClear = ThemeService.Resolve(new AppSettings { ThemeTone = "clear" }, new WallpaperColors(Colors.WhiteSmoke, null)).Card;
        Check("açık, saydam ve parlak zeminde saydam tonlar",
            ThemeService.IsLight(light) && clear.StartsWith("#73") && !ThemeService.IsLight(clear)
            && brightClear.StartsWith("#99") && ThemeService.IsLight(brightClear));
        Check("tona uyan özel kart rengi korunur",
            ThemeService.Resolve(new AppSettings { ThemeTone = "dark", CardColor = "#E0102418" }, null).Card == "#E0102418"
            && ThemeService.Resolve(new AppSettings { ThemeTone = "light", CardColor = "#F5F7F1E6" }, null).Card == "#F5F7F1E6");
        Check("otomatik kontrast parlak orta tonda koyu yazıya geçer",
            ThemeService.IsLight("#FF40C040") && !ThemeService.IsLight("#FF1C1C22") && !ThemeService.IsLight("#FF3B5BA0"));

        var pixels = new byte[4 * 4 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            bool blue = i < pixels.Length * 3 / 4;
            pixels[i] = (byte)(blue ? 220 : 40); pixels[i + 1] = 60; pixels[i + 2] = (byte)(blue ? 30 : 200); pixels[i + 3] = 255;
        }
        var colors = WallpaperPalette.Analyze(BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgra32, null, pixels, 16));
        Check("baskın canlı renk bulunur", colors.Vivid is { } vivid && vivid.B > vivid.R * 3);
        for (int i = 0; i < pixels.Length; i += 4) pixels[i] = pixels[i + 1] = pixels[i + 2] = 128;
        Check("gri görselde vurgu üretilmez",
            WallpaperPalette.Analyze(BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgra32, null, pixels, 16)).Vivid is null);

        Check("stiller aynı durak sayısını üretir",
            new[] { "glass", "minimal", "dynamic" }.Select(s => Glass.Surface(Colors.Navy, s, Colors.Red).GradientStops.Count).Distinct().Count() == 1
            && new[] { "glass", "minimal", "dynamic" }.Select(s => Glass.Rim(false, s, Colors.Red).GradientStops.Count).Distinct().Count() == 1);

        var chosen = new AppSettings { ThemeStyle = "dynamic", ThemeTone = "clear", WallpaperPalette = true, CursorLight = false };
        var document = SettingsBackup.Create(chosen, new BackupSelection());
        var restored = SettingsBackup.Merge(new AppSettings(), document, new BackupSelection());
        Check("görünüm yedeği stil, ton, palet ve ışığı taşır",
            restored is { ThemeStyle: "dynamic", ThemeTone: "clear", WallpaperPalette: true, CursorLight: false });
        foreach (var key in new[] { "ThemeStyle", "ThemeTone", "WallpaperPalette", "CursorLight" }) document.Values.Remove(key);
        Check("eski yedek yeni tercihleri sıfırlamaz",
            SettingsBackup.Merge(chosen, document, new BackupSelection()) is { ThemeStyle: "dynamic", ThemeTone: "clear", WallpaperPalette: true, CursorLight: false });
        bool rejected = false;
        try { SettingsBackup.Merge(new AppSettings(), SettingsBackup.Create(new AppSettings { ThemeStyle = "neon" }, new BackupSelection()), new BackupSelection()); }
        catch (InvalidDataException) { rejected = true; }
        Check("geçersiz stil reddedilir", rejected);

        var power = new AppSettings { PeripheralPin = "HID|Fare|", EarbudScan = true, PeripheralNames = new() { ["HID|Fare|"] = "Farem" }, PeripheralLow = new() { ["HID|Fare|"] = 25 } };
        var saved = SettingsBackup.Create(power, new BackupSelection());
        var back = SettingsBackup.Merge(new AppSettings(), saved, new BackupSelection());
        Check("yedek pil ayarlarını taşır", back is { PeripheralPin: "HID|Fare|", EarbudScan: true } &&
            back.PeripheralNames["HID|Fare|"] == "Farem" && back.PeripheralLow["HID|Fare|"] == 25);
        foreach (var key in new[] { "PeripheralPin", "PeripheralNames", "PeripheralLow", "PeripheralAlerts", "EarbudScan", "HiddenPeripherals", "BatteryWarning" }) saved.Values.Remove(key);
        Check("pil ayarı olmayan eski yedek kabul edilir", SettingsBackup.Merge(power, saved, new BackupSelection()).PeripheralPin == "HID|Fare|");
    }
}

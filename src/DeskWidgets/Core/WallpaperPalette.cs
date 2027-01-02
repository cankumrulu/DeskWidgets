using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Tools;
using Microsoft.Win32;

namespace DeskWidgets.Core;

/// <summary>Duvar kâğıdının ortalama rengi ve (gri değilse) baskın canlı rengi.</summary>
internal sealed record WallpaperColors(Color Average, Color? Vivid);

/// <summary>
/// Rengi ekran yakalamadan, duvar kâğıdı dosyasının küçük bir kopyasından okur. Yalnızca dosya değişince
/// çalışır; piksel verisi saklanmaz.
/// </summary>
internal static class WallpaperPalette
{
    private const int SampleWidth = 64;
    private static AppSettings? _settings;
    private static Action? _changed;
    private static Dispatcher? _dispatcher;
    private static string? _key;

    internal static WallpaperColors? Current { get; private set; }

    /// <summary>Palet ya da saydam ton istenmiyorsa hiçbir şey dinlenmez.</summary>
    internal static void Sync(AppSettings settings, Action changed)
    {
        bool wanted = settings.WallpaperPalette || settings.ThemeTone == "clear";
        if (!wanted)
        {
            if (_settings is null) return;
            SystemEvents.UserPreferenceChanged -= PreferenceChanged;
            Wallpaper.Changed -= Refresh;
            _settings = null;
            _changed = null;
            _key = null;
            Current = null;
            return;
        }
        if (_settings is null)
        {
            SystemEvents.UserPreferenceChanged += PreferenceChanged;
            Wallpaper.Changed += Refresh;
        }
        (_settings, _changed, _dispatcher) = (settings, changed, Dispatcher.CurrentDispatcher);
        Refresh();
    }

    private static void PreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Desktop) _dispatcher?.BeginInvoke(Refresh);
    }

    private static async void Refresh()
    {
        if (_settings is not { } settings) return;
        try
        {
            string path = settings.Wallpaper is { } chosen && Wallpaper.Resolve(chosen) is { } source
                ? source.Preview
                : Wallpaper.Current();
            if (!File.Exists(path)) return;
            string key = path + "|" + File.GetLastWriteTimeUtc(path).Ticks;
            if (key == _key) return;
            _key = key;
            var colors = await Task.Run(() => ReadAsync(path));
            // Beklerken palet kapatılmış ya da duvar kâğıdı yeniden değişmiş olabilir.
            if (_key != key || colors == Current) return;
            Current = colors;
            _changed?.Invoke();
        }
        catch (Exception ex)
        {
            Logger.Error("Duvar kâğıdı rengi okunamadı: " + ex.GetType().Name, null);
        }
    }

    private static async Task<WallpaperColors?> ReadAsync(string path)
    {
        Stream stream;
        var kind = Wallpaper.KindOf(path);
        // Video ve web dosyalarında Windows'un küçük resmi kullanılır.
        if (kind is WallpaperKind.Media or WallpaperKind.Legacy or WallpaperKind.Web
            && Path.GetExtension(path).ToLowerInvariant() is not (".gif" or ".webp" or ".apng" or ".avif"))
        {
            if (kind == WallpaperKind.Web) return null;
            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(Path.GetFullPath(path));
            using var thumbnail = await file.GetThumbnailAsync(Windows.Storage.FileProperties.ThumbnailMode.SingleItem, 96);
            if (thumbnail is null || thumbnail.Type != Windows.Storage.FileProperties.ThumbnailType.Image) return null;
            stream = new MemoryStream();
            await thumbnail.AsStreamForRead().CopyToAsync(stream);
            stream.Position = 0;
        }
        else stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var owned = stream;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = SampleWidth;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return Analyze(image);
    }

    internal static WallpaperColors Analyze(BitmapSource image)
    {
        if (image.Format != PixelFormats.Bgra32) image = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int width = image.PixelWidth, height = image.PixelHeight;
        var pixels = new byte[width * height * 4];
        image.CopyPixels(pixels, width * 4, 0);
        // 12 renk dilimi; her dilimde doygun ve parlak pikseller ağır basar.
        var buckets = new double[12, 4];
        double red = 0, green = 0, blue = 0, count = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] < 128) continue;
            byte b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
            red += r; green += g; blue += b; count++;
            int max = Math.Max(r, Math.Max(g, b)), spread = max - Math.Min(r, Math.Min(g, b));
            if (spread < 40 || max < 60) continue;
            double hue = max == r ? (g - b) / (double)spread : max == g ? 2 + (b - r) / (double)spread : 4 + (r - g) / (double)spread;
            int bucket = (int)Math.Floor((hue + 6) % 6 * 2) % 12;
            double weight = (double)spread * spread / max;
            buckets[bucket, 0] += weight; buckets[bucket, 1] += r * weight;
            buckets[bucket, 2] += g * weight; buckets[bucket, 3] += b * weight;
        }
        if (count == 0) return new(Colors.Black, null);
        var average = Color.FromRgb((byte)(red / count), (byte)(green / count), (byte)(blue / count));
        int best = 0;
        for (int i = 1; i < 12; i++) if (buckets[i, 0] > buckets[best, 0]) best = i;
        double total = buckets[best, 0];
        // Neredeyse gri görselde tek tük renkli piksel palet sayılmaz.
        if (total < count * 2) return new(average, null);
        double scale = 235 / Math.Max(buckets[best, 1], Math.Max(buckets[best, 2], buckets[best, 3]));
        return new(average, Color.FromRgb((byte)(buckets[best, 1] * scale), (byte)(buckets[best, 2] * scale), (byte)(buckets[best, 3] * scale)));
    }
}

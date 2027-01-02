using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using DeskWidgets.Core;

namespace DeskWidgets.Tools;

public enum ImageKind { Png, Jpg }

/// <summary>
/// Resim dönüştürme: PNG/JPG çevir, küçült, birden çok resmi tek PDF yap.
/// Çıktı her zaman yeni bir dosyadır; var olan hiçbir dosyanın üzerine yazılmaz, kaynak dosyaya dokunulmaz.
/// </summary>
public static class FileConverter
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp" };

    public static bool IsImage(string path) => File.Exists(path) && Extensions.Contains(Path.GetExtension(path));

    /// <summary>İstenen ad doluysa "ad (2).uzantı", "ad (3).uzantı"… olarak ilk boş olanı verir.</summary>
    internal const string TempPrefix = ".dw-";

    /// <summary>Kaynağın klasöründe yarım kalırsa tanınan geçici ad.</summary>
    internal static string TempPath(string folder, string extension = "") => Path.Combine(folder, $"{TempPrefix}{Guid.NewGuid():N}{extension}");

    internal static void Discard(string temp)
    {
        try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static void ReportConverted(IReadOnlyList<string> made, string? error = null) =>
        ToastWindow.Show(made.Count > 0 ? L.T("Dönüştürüldü") : L.T("Dönüştürülemedi"),
            made.Count == 0 ? error ?? L.T("Yeni dosya yazılamadı.")
            : error is not null ? L.F($"{made.Count} dosya oluşturuldu, bazıları çevrilemedi.")
            : made.Count == 1 ? L.F($"{Path.GetFileName(made[0])} kaynağın yanında oluşturuldu.")
            : L.F($"{made.Count} yeni dosya oluşturuldu."));

    public static string UniquePath(string desired)
    {
        if (!File.Exists(desired) && !Directory.Exists(desired)) return desired;
        string folder = Path.GetDirectoryName(desired) ?? "";
        string name = Path.GetFileNameWithoutExtension(desired), ext = Path.GetExtension(desired);
        for (int i = 2; ; i++)
        {
            string candidate = Path.Combine(folder, $"{name} ({i}){ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
    }

    /// <summary>
    /// Resmi <paramref name="kind"/> biçimine çevirir; <paramref name="maxSide"/> &gt; 0 ise uzun kenarı o değere indirir (büyütmez).
    /// Yeni dosyanın yolunu döndürür; çözülemeyen resimde null.
    /// </summary>
    public static string? ConvertImage(string source, ImageKind kind, int maxSide = 0, int quality = 90)
    {
        var frame = Load(source);
        if (frame is null) return null;
        BitmapSource image = Shrink(frame, maxSide);
        if (kind == ImageKind.Jpg) image = OnWhite(image);

        BitmapEncoder encoder = kind == ImageKind.Png ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = Math.Clamp(quality, 1, 100) };
        encoder.Frames.Add(BitmapFrame.Create(image));

        string suffix = maxSide > 0 ? " (küçük)" : "";
        // Büyütülmeyen resim "küçük" diye adlandırılmaz.
        if (maxSide > 0 && Math.Max(frame.PixelWidth, frame.PixelHeight) <= maxSide) suffix = "";
        string baseName = Path.GetFileNameWithoutExtension(source) + suffix;
        string extension = kind == ImageKind.Png ? ".png" : ".jpg";
        return WriteNew(Path.Combine(Path.GetDirectoryName(source) ?? "", baseName + extension), encoder);
    }

    /// <summary>Resimleri verilen sırayla, her biri bir sayfa olacak biçimde tek PDF yapar.</summary>
    public static string? ToPdf(IReadOnlyList<string> sources, string? fileName = null, int quality = 90)
    {
        var pages = new List<(byte[] Jpeg, int Width, int Height)>();
        foreach (var source in sources)
        {
            if (Load(source) is not { } frame) continue;
            var flat = OnWhite(frame);
            var encoder = new JpegBitmapEncoder { QualityLevel = Math.Clamp(quality, 1, 100) };
            encoder.Frames.Add(BitmapFrame.Create(flat));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            pages.Add((stream.ToArray(), flat.PixelWidth, flat.PixelHeight));
        }
        if (pages.Count == 0) return null;

        string folder = Path.GetDirectoryName(sources[0]) ?? "";
        string name = fileName ?? (sources.Count == 1 ? Path.GetFileNameWithoutExtension(sources[0]) : "Resimler");
        string path = UniquePath(Path.Combine(folder, name + ".pdf"));
        var pdf = BuildPdf(pages);
        try
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            file.Write(pdf);
        }
        catch (IOException)
        {
            return null;
        }
        return path;
    }

    // ---- İç işler ----

    private static BitmapSource? Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            frame.Freeze();
            return Upright(frame);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or FileFormatException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Telefon fotoğrafları yan kaydedilip yönü EXIF'e yazılır; yeni dosyada o bilgi kalmayacağı için pikseller döndürülür.</summary>
    private static BitmapSource Upright(BitmapFrame frame)
    {
        int orientation = 1;
        try
        {
            if (frame.Metadata is BitmapMetadata metadata)
                foreach (var query in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" }) // JPEG, TIFF
                    if (metadata.ContainsQuery(query) && metadata.GetQuery(query) is ushort value) orientation = value;
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException) { }

        var (angle, mirror) = orientation switch
        {
            2 => (0, true), 3 => (180, false), 4 => (180, true),
            5 => (90, true), 6 => (90, false), 7 => (270, true), 8 => (270, false),
            _ => (0, false),
        };
        if (angle == 0 && !mirror) return frame;
        var turn = new TransformGroup();
        turn.Children.Add(new RotateTransform(angle));
        if (mirror) turn.Children.Add(new ScaleTransform(-1, 1));
        var upright = new TransformedBitmap(frame, turn);
        upright.Freeze();
        return upright;
    }

    private static BitmapSource Shrink(BitmapSource image, int maxSide)
    {
        int longest = Math.Max(image.PixelWidth, image.PixelHeight);
        if (maxSide <= 0 || longest <= maxSide) return image;
        double scale = (double)maxSide / longest;
        var scaled = new TransformedBitmap(image, new ScaleTransform(scale, scale));
        scaled.Freeze();
        return scaled;
    }

    /// <summary>Saydam alanları beyaza boyar (JPG ve PDF saydamlık taşımaz).</summary>
    private static BitmapSource OnWhite(BitmapSource image)
    {
        double width = image.PixelWidth * 96.0 / image.DpiX, height = image.PixelHeight * 96.0 / image.DpiY;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            context.DrawImage(image, new Rect(0, 0, width, height));
        }
        var target = new RenderTargetBitmap(image.PixelWidth, image.PixelHeight, 96.0 * image.PixelWidth / width, 96.0 * image.PixelHeight / height, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    private static string? WriteNew(string desired, BitmapEncoder encoder)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            string path = UniquePath(desired);
            try
            {
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write); // Var olanın üzerine asla yazmaz.
                encoder.Save(file);
                return path;
            }
            catch (IOException) when (File.Exists(path)) { } // Başka biri aynı anda aldı; sıradaki ada geç.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        return null;
    }

    /// <summary>Her sayfası tek bir JPEG olan en küçük geçerli PDF.</summary>
    private static byte[] BuildPdf(List<(byte[] Jpeg, int Width, int Height)> pages)
    {
        using var output = new MemoryStream();
        var offsets = new List<long>();
        void Text(string s) => output.Write(Encoding.ASCII.GetBytes(s));
        void Begin(int id) { offsets.Add(output.Position); Text($"{id} 0 obj\n"); }
        string Num(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        Text("%PDF-1.4\n");
        // Nesneler: 1 katalog, 2 sayfa ağacı, sonra her sayfa için üç nesne (sayfa, içerik, resim).
        Begin(1); Text("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Begin(2);
        Text("<< /Type /Pages /Count " + pages.Count + " /Kids [" + string.Join(" ", pages.Select((_, i) => $"{3 + i * 3} 0 R")) + "] >>\nendobj\n");
        for (int i = 0; i < pages.Count; i++)
        {
            var (jpeg, width, height) = pages[i];
            int page = 3 + i * 3, content = page + 1, image = page + 2;
            // Piksel → punto (96 dpi varsayımı); çok büyükse PDF sınırına (14400) sığdır.
            double w = width * 0.75, h = height * 0.75, fit = Math.Min(1, 14400 / Math.Max(w, h));
            w *= fit; h *= fit;
            Begin(page);
            Text($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Num(w)} {Num(h)}] /Resources << /XObject << /Im0 {image} 0 R >> >> /Contents {content} 0 R >>\nendobj\n");
            string draw = $"q {Num(w)} 0 0 {Num(h)} 0 0 cm /Im0 Do Q";
            Begin(content);
            Text($"<< /Length {draw.Length} >>\nstream\n{draw}\nendstream\nendobj\n");
            Begin(image);
            Text($"<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
            output.Write(jpeg);
            Text("\nendstream\nendobj\n");
        }
        long xref = output.Position;
        Text($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets) Text(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Text($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }
}

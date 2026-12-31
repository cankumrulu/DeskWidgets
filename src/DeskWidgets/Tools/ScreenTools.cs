using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskWidgets.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Tools;

/// <summary>Ekran görüntüsü, ekrandan yazı okuma (OCR), renk seçme ve görüntü iğneleme.</summary>
public static class ScreenTools
{
    private static bool _busy;

    /// <summary>Görüntülerin klasörü; testlerde başka bir klasöre yönlendirilebilir.</summary>
    public static string Folder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "DeskWidgets");

    public static Task CaptureAsync() => Run(false, overlay =>
    {
        if (overlay.Shot is not { } image) return Task.CompletedTask;
        CopyImage(image);
        var path = Save(image);
        ToastWindow.Show(L.T("Ekran görüntüsü alındı"), L.F($"Panoya kopyalandı ve kaydedildi:\n{path}"));
        return Task.CompletedTask;
    });

    /// <summary>İmleç hangi ekrandaysa tamamını alır: panoya kopyalar ve kaydeder.</summary>
    public static async Task FullScreenAsync()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await Task.Delay(200);
            var image = Grab(Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds);
            CopyImage(image);
            var path = Save(image);
            ToastWindow.Show(L.T("Ekran görüntüsü alındı"), L.F($"Panoya kopyalandı ve kaydedildi:\n{path}"));
        }
        catch (Exception ex)
        {
            Logger.Error("Ekran görüntüsü alınamadı", ex);
            ToastWindow.Show(L.T("İşlem yapılamadı"), ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Resmi aynı klasöre JPG olarak kaydeder (var olanın üstüne yazmaz); yeni yolu döndürür.</summary>
    public static string? SaveAsJpeg(string path)
    {
        try
        {
            var source = new BitmapImage();
            source.BeginInit();
            source.UriSource = new Uri(path);
            source.CacheOption = BitmapCacheOption.OnLoad;
            source.EndInit();

            var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source));
            var target = Path.ChangeExtension(path, ".jpg");
            for (int i = 2; File.Exists(target); i++)
                target = Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)} ({i}).jpg");
            using var stream = File.Create(target);
            encoder.Save(stream);
            return target;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            Logger.Error($"JPG'ye çevrilemedi: {path}", ex);
            return null;
        }
    }

    public static Task ReadTextAsync() => Run(false, async overlay =>
    {
        if (overlay.Shot is not { } image) return;
        var text = await RecognizeAsync(image);
        if (text is null) ToastWindow.Show(L.T("Yazı okunamadı"), L.T("Windows'ta OCR dil paketi yüklü değil."));
        else if (text.Length == 0) ToastWindow.Show(L.T("Yazı bulunamadı"), L.T("Seçtiğin bölgede okunabilir metin yok."));
        else
        {
            Clipboard.SetDataObject(text, true);
            ToastWindow.Show(L.T("Yazı kopyalandı"), text.Length > 200 ? text[..200] + "…" : text);
        }
    });

    public static Task PickColorAsync() => Run(true, overlay =>
    {
        if (overlay.Color is not { } color) return Task.CompletedTask;
        var hex = ScreenOverlay.Hex(color);
        Clipboard.SetDataObject(hex, true);
        ToastWindow.Show(L.T("Renk kopyalandı"), L.F($"{hex}   RGB({color.R}, {color.G}, {color.B})"));
        return Task.CompletedTask;
    });

    public static Task PinAsync() => Run(false, overlay =>
    {
        if (overlay.Shot is { } image) Pin(image);
        return Task.CompletedTask;
    });

    private sealed record Selection(BitmapSource? Shot, Color? Color);

    private static async Task Run(bool pickColor, Func<Selection, Task> then)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            // Komut kutusu ya da menü ekrandan kaybolsun.
            await Task.Delay(200);
            var screen = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
            var shot = Grab(screen);

            var overlay = new ScreenOverlay(shot, screen, pickColor);
            overlay.ShowDialog();

            var crop = overlay.Region is { } region ? Freeze(new CroppedBitmap(shot, region)) : null;
            await then(new Selection(crop, overlay.PickedColor));
        }
        catch (Exception ex)
        {
            Logger.Error("Ekran aracı başarısız", ex);
            ToastWindow.Show(L.T("İşlem yapılamadı"), ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    public static BitmapSource Grab(System.Drawing.Rectangle area)
    {
        using var bitmap = new System.Drawing.Bitmap(area.Width, area.Height);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            graphics.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);

        var handle = bitmap.GetHbitmap();
        try
        {
            return Freeze(Imaging.CreateBitmapSourceFromHBitmap(handle, IntPtr.Zero, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions()));
        }
        finally
        {
            DeleteObject(handle);
        }
    }

    private static BitmapSource Freeze(BitmapSource image)
    {
        image.Freeze();
        return image;
    }

    private static void CopyImage(BitmapSource image)
    {
        try
        {
            Clipboard.SetImage(image);
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            Logger.Error("Görüntü panoya kopyalanamadı", ex);
        }
    }

    private static byte[] Png(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static string Save(BitmapSource image)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, $"ekran-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
        File.WriteAllBytes(path, Png(image));
        return path;
    }

    /// <summary>Windows'un yerleşik OCR'ı; internet gerekmez. Dil paketi yoksa null.</summary>
    public static async Task<string?> RecognizeAsync(BitmapSource image)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null) return null;

        // Küçük yazılar büyütülünce daha iyi okunuyor.
        double factor = Math.Min(2.0, OcrEngine.MaxImageDimension / (double)Math.Max(image.PixelWidth, image.PixelHeight));
        var scaled = new TransformedBitmap(image, new ScaleTransform(factor, factor));

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(Png(scaled));
            await writer.StoreAsync();
        }
        var decoder = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap);
        return string.Join(Environment.NewLine, result.Lines.Select(l => l.Text));
    }

    /// <summary>Görüntüyü her zaman üstte duran küçük bir pencereye koyar.</summary>
    private static void Pin(BitmapSource image)
    {
        double scale = Forms.Screen.PrimaryScreen!.Bounds.Width / SystemParameters.PrimaryScreenWidth;
        var view = new Image { Source = image, Width = image.PixelWidth / scale, Height = image.PixelHeight / scale };
        var window = new Window
        {
            Title = L.T("İğnelenen görüntü"),
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            SizeToContent = SizeToContent.WidthAndHeight,
            Topmost = true,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new Border { BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray, Child = view },
            Cursor = Cursors.SizeAll,
        };

        window.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) window.Close();
            else window.DragMove();
        };
        window.KeyDown += (_, e) => { if (e.Key == Key.Escape) window.Close(); };
        window.MouseWheel += (_, e) =>
        {
            double factor = e.Delta > 0 ? 1.1 : 1 / 1.1;
            var width = Math.Clamp(view.Width * factor, 60, SystemParameters.PrimaryScreenWidth);
            view.Height *= width / view.Width;
            view.Width = width;
        };

        var menu = new ContextMenu();
        void Add(string header, Action action)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add("Kopyala", () => CopyImage(image));
        Add("Kaydet", () => ToastWindow.Show(L.T("Kaydedildi"), Save(image)));
        Add("Kapat  (çift tık / Esc)", window.Close);
        window.ContextMenu = menu;
        window.Show();
    }

    public static void OpenFolder()
    {
        Directory.CreateDirectory(Folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Folder}\"") { UseShellExecute = true });
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);
}

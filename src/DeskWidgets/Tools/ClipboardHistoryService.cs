using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Uygulama açıkken kopyalanan metin, bağlantı ve resimler. Yalnızca bellekte tutulur, diske yazılmaz.</summary>
public sealed class ClipboardHistoryService : IDisposable
{
    private const int MaxItems = 30, MaxImages = 5;
    private const long MaxPixels = 6_000_000;
    private const int MaxLength = 20_000;
    private const int WmClipboardUpdate = 0x031D;

    private readonly Func<bool> _enabled;
    private readonly List<ClipItem> _items = new();
    private readonly HwndSource _listener;

    public ClipboardHistoryService(Func<bool> enabled)
    {
        _enabled = enabled;
        // Yalnızca pano bildirimi alan görünmez pencere.
        _listener = new HwndSource(new HwndSourceParameters("DeskWidgets.ClipboardHistory") { ParentWindow = new IntPtr(-3) });
        _listener.AddHook(Hook);
        if (!AddClipboardFormatListener(_listener.Handle)) Logger.Error("Pano geçmişi dinlenemiyor");
    }

    /// <summary>Sabitlenenler üstte, gerisi en yeniden eskiye.</summary>
    public IReadOnlyList<ClipItem> Items => _items.OrderByDescending(i => i.Pinned).ToList();

    /// <summary>Sabitlenmemişleri siler.</summary>
    public void Clear() => _items.RemoveAll(i => !i.Pinned);

    public void Remove(ClipItem item) => _items.Remove(item);

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmClipboardUpdate && _enabled()) _listener.Dispatcher.InvokeAsync(ReadAsync);
        return IntPtr.Zero;
    }

    private async Task ReadAsync()
    {
        // Kopyalayan uygulama panoyu kısa süre kilitli tutabiliyor; birkaç kez dene.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                var data = Clipboard.GetDataObject();
                if (data is null || IsPrivate(data)) return;

                if (data.GetData(DataFormats.UnicodeText) is string text)
                {
                    if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return;
                    Add(new ClipItem { Kind = ClipItem.IsLink(text) ? ClipKind.Link : ClipKind.Text, Text = text, Key = "t:" + text });
                }
                else if (data.GetDataPresent(DataFormats.Bitmap) && Clipboard.GetImage() is { } image)
                {
                    if ((long)image.PixelWidth * image.PixelHeight > MaxPixels) return;
                    image.Freeze();
                    Add(new ClipItem { Kind = ClipKind.Image, Image = image, Key = "i:" + Fingerprint(image) });
                }
                return;
            }
            catch (ExternalException)
            {
                await Task.Delay(60);
            }
        }
    }

    private void Add(ClipItem item)
    {
        // Aynısı daha önce varsa yenisi onun yerine geçer; sabitliği korunur.
        var same = _items.FirstOrDefault(i => i.Key == item.Key);
        if (same is not null)
        {
            item.Pinned = same.Pinned;
            _items.Remove(same);
        }
        _items.Insert(0, item);

        Trim(i => i.Kind != ClipKind.Image, MaxItems);
        Trim(i => i.Kind == ClipKind.Image, MaxImages);
    }

    private void Trim(Func<ClipItem, bool> group, int max)
    {
        var extra = _items.Where(i => group(i) && !i.Pinned).Skip(max).ToList();
        foreach (var item in extra) _items.Remove(item);
    }

    /// <summary>Resmin tamamını okumadan, boyut ve birkaç satırından kısa bir imza çıkarır.</summary>
    private static string Fingerprint(BitmapSource image)
    {
        var hash = new HashCode();
        hash.Add(image.PixelWidth);
        hash.Add(image.PixelHeight);
        var row = new byte[image.PixelWidth * 4];
        var converted = new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        for (int i = 0; i < 16; i++)
        {
            converted.CopyPixels(new Int32Rect(0, image.PixelHeight * i / 16, image.PixelWidth, 1), row, row.Length, 0);
            foreach (var value in row) hash.Add(value);
        }
        return hash.ToHashCode().ToString("X");
    }

    /// <summary>Parola yöneticileri "geçmişe alma" işareti koyar; bunlara uyulur.</summary>
    private static bool IsPrivate(IDataObject data)
    {
        if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")) return true;
        if (data.GetDataPresent("Clipboard Viewer Ignore")) return true;
        return data.GetData("CanIncludeInClipboardHistory") is MemoryStream flag && flag.Length >= 4 &&
               new BinaryReader(flag).ReadInt32() == 0;
    }

    public void Dispose()
    {
        RemoveClipboardFormatListener(_listener.Handle);
        _listener.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
}

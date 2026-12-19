using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskWidgets.Docking;

/// <summary>Bir dosyanın ya da "shell:AppsFolder\…" uygulamasının büyük, saydam ikonu (Gezgin'in gösterdiği).</summary>
public static class ShellIcon
{
    private static readonly Dictionary<string, BitmapSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static BitmapSource? Get(string parsingName, bool fresh = false)
    {
        // Geri Dönüşüm Kutusu gibi ikonu değişen öğeler yeniden okunur.
        if (fresh || !Cache.TryGetValue(parsingName, out var icon)) Cache[parsingName] = icon = Load(parsingName);
        return icon;
    }

    /// <summary>
    /// Dosyanın Windows'un küçük resmi (PDF ilk sayfası, video karesi, belge görünümü…); yoksa büyük ikon.
    /// Normalleştirme yapılmaz: gerçek oranlar korunur. Yavaş olabilir, arka planda çağır.
    /// </summary>
    public static BitmapSource? Thumbnail(string path, int size)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory) != 0) return null;
        var handle = IntPtr.Zero;
        try
        {
            const int biggerSizeOk = 0x1;
            if (factory.GetImage(new NativeSize { Width = size, Height = size }, biggerSizeOk, out handle) != 0) return null;
            if (GetObject(handle, Marshal.SizeOf<DibSection>(), out var dib) == 0 || dib.Bits == IntPtr.Zero || dib.BitsPixel != 32) return null;
            int width = dib.Width, height = dib.Height, stride = width * 4;
            var pixels = new byte[stride * height];
            bool bottomUp = dib.HeaderHeight > 0;
            for (int row = 0; row < height; row++)
                Marshal.Copy(dib.Bits + (bottomUp ? height - 1 - row : row) * stride, pixels, row * stride, stride);
            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bitmap.Freeze();
            return bitmap;
        }
        finally
        {
            if (handle != IntPtr.Zero) DeleteObject(handle);
            Marshal.ReleaseComObject(factory);
        }
    }

    private static BitmapSource? Load(string parsingName)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out var factory) != 0) return null;

        var handle = IntPtr.Zero;
        try
        {
            const int biggerSizeOk = 0x1, iconOnly = 0x4;
            if (factory.GetImage(new NativeSize { Width = 256, Height = 256 }, biggerSizeOk | iconOnly, out handle) != 0) return null;

            // CreateBitmapSourceFromHBitmap saydamlığı kaybettiği için pikselleri doğrudan okuyoruz.
            if (GetObject(handle, Marshal.SizeOf<DibSection>(), out var dib) == 0 || dib.Bits == IntPtr.Zero || dib.BitsPixel != 32)
                return null;
            int width = dib.Width, height = dib.Height, stride = width * 4;
            var pixels = new byte[stride * height];
            bool bottomUp = dib.HeaderHeight > 0;
            for (int row = 0; row < height; row++)
                Marshal.Copy(dib.Bits + (bottomUp ? height - 1 - row : row) * stride, pixels, row * stride, stride);

            var bitmap = Normalize(BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride), pixels);
            bitmap.Freeze();
            return bitmap;
        }
        finally
        {
            if (handle != IntPtr.Zero) DeleteObject(handle);
            Marshal.ReleaseComObject(factory);
        }
    }

    /// <summary>
    /// İkonların kenar boşlukları birbirinden çok farklı; hepsi Dock'ta aynı büyüklükte görünsün diye
    /// saydam kenarlar kırpılır ve dolu kısım kare bir alana ortalanır.
    /// </summary>
    private static BitmapSource Normalize(BitmapSource source, byte[] pixels)
    {
        int width = source.PixelWidth, height = source.PixelHeight;
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (pixels[(y * width + x) * 4 + 3] <= 16) continue; // Soluk gölgeler sınır sayılmaz.
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        if (right < 0) return source;

        int contentWidth = right - left + 1, contentHeight = bottom - top + 1;
        int content = Math.Max(contentWidth, contentHeight);
        int side = content + 2 * Math.Max(1, content / 32);
        var square = new byte[side * side * 4];
        int offsetX = (side - contentWidth) / 2, offsetY = (side - contentHeight) / 2;
        for (int y = 0; y < contentHeight; y++)
            Buffer.BlockCopy(pixels, ((top + y) * width + left) * 4, square, ((offsetY + y) * side + offsetX) * 4, contentWidth * 4);
        return BitmapSource.Create(side, side, 96, 96, PixelFormats.Pbgra32, null, square, side * 4);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width, Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DibSection
    {
        // BITMAP
        public int Type, Width, Height, WidthBytes;
        public short Planes, BitsPixel;
        public IntPtr Bits;
        // BITMAPINFOHEADER
        public int HeaderSize, HeaderWidth, HeaderHeight;
        public short HeaderPlanes, HeaderBitCount;
        public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
        // Kalan alanlar
        public int Mask0, Mask1, Mask2;
        public IntPtr Section;
        public int Offset;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(NativeSize size, int flags, out IntPtr bitmap);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string name, IntPtr context, ref Guid iid, out IShellItemImageFactory item);

    [DllImport("gdi32.dll")] private static extern int GetObject(IntPtr handle, int size, out DibSection value);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
}

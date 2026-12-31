using System.Collections.Concurrent;
using System.Buffers;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DeskWidgets.Docking;

/// <summary>Bir dosyanın ya da "shell:AppsFolder\…" uygulamasının büyük, saydam ikonu (Gezgin'in gösterdiği).</summary>
public static class ShellIcon
{
    private static readonly ConcurrentDictionary<string, PackedIcon?> Warm = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, LinkedListNode<(string Name, BitmapSource? Icon)>> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<(string Name, BitmapSource? Icon)> Recent = new();
    private static long _bytes;
    private const int Budget = 12 * 1024 * 1024;

    // Keep the exact premultiplied pixels, including transparent edges.
    internal sealed record PackedIcon(int Width, int Height, byte[] Data)
    {
        internal static PackedIcon Pack(BitmapSource image)
        {
            int w = image.PixelWidth, h = image.PixelHeight, length = checked(w * h * 4);
            var pixels = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                image.CopyPixels(pixels, w * 4, 0);
                using var stream = new MemoryStream();
                using (var zip = new DeflateStream(stream, CompressionLevel.Fastest, true))
                    zip.Write(pixels, 0, length);
                return new PackedIcon(w, h, stream.ToArray());
            }
            finally { ArrayPool<byte>.Shared.Return(pixels); }
        }

        internal BitmapSource Unpack()
        {
            int length = checked(Width * Height * 4);
            var pixels = ArrayPool<byte>.Shared.Rent(length);
            try
            {
                using var zip = new DeflateStream(new MemoryStream(Data, false), CompressionMode.Decompress);
                zip.ReadExactly(pixels, 0, length);
                var icon = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Pbgra32, null, pixels, Width * 4);
                icon.Freeze();
                return icon;
            }
            finally { ArrayPool<byte>.Shared.Return(pixels); }
        }
    }

    private static long Cost(BitmapSource? image) => image == null ? 0 : 4L * image.PixelWidth * image.PixelHeight;

    public static BitmapSource? Get(string parsingName, bool fresh = false)
    {
        lock (Cache)
        {
            if (!fresh && Cache.TryGetValue(parsingName, out var hit))
            {
                Recent.Remove(hit);
                Recent.AddFirst(hit);
                return hit.Value.Icon;
            }
        }
        // Shell calls and decompression must not hold the UI cache lock.
        if (fresh) Warm.TryRemove(parsingName, out _);
        var icon = !fresh && Warm.TryGetValue(parsingName, out var packed) ? packed?.Unpack() : Load(parsingName);
        lock (Cache)
        {
            if (Cache.Remove(parsingName, out var previous))
            {
                Recent.Remove(previous);
                _bytes -= Cost(previous.Value.Icon);
            }
            Cache[parsingName] = Recent.AddFirst((parsingName, icon));
            _bytes += Cost(icon);
            while ((_bytes > Budget || Cache.Count > 512) && Recent.Last is { } last)
            {
                _bytes -= Cost(last.Value.Icon);
                Cache.Remove(last.Value.Name);
                Recent.RemoveLast();
            }
        }
        return icon;
    }

    private static readonly ConditionalWeakTable<BitmapSource, ConcurrentDictionary<int, BitmapSource>> Fitted = new();

    /// <summary>
    /// İkonun <paramref name="size"/> birimlik yerde ekrandaki piksel sayısına indirilmiş hali. Yazılım çizimi
    /// büyük bitmap'i küçültürken kenarları tırtıklı bıraktığı için küçültme burada bir kez yapılır.
    /// </summary>
    public static BitmapSource? Fit(BitmapSource? source, double size)
    {
        if (source is null) return null;
        int pixels = (int)Math.Round(size * GetDpiForSystem() / 96.0);
        if (pixels <= 0 || source.PixelWidth <= pixels) return source;
        return Fitted.GetOrCreateValue(source).GetOrAdd(pixels, side => Shrink(source, side));
    }

    /// <summary>Alan ortalamasıyla küçültme: her hedef piksel, kapladığı kaynak piksellerin payı kadar ortalamasıdır.</summary>
    public static BitmapSource Shrink(BitmapSource source, int width)
    {
        var input = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        int w = input.PixelWidth, h = input.PixelHeight;
        int height = Math.Max(1, (int)Math.Round(h * (double)width / w));
        var from = new byte[w * h * 4];
        input.CopyPixels(from, w * 4, 0);
        var to = new byte[width * height * 4];
        double sx = (double)w / width, sy = (double)h / height;
        var sum = new double[4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double left = x * sx, right = left + sx, top = y * sy, bottom = top + sy, total = 0;
                Array.Clear(sum);
                for (int v = (int)top; v < Math.Min(h, Math.Ceiling(bottom)); v++)
                {
                    double tall = Math.Min(bottom, v + 1) - Math.Max(top, v);
                    for (int u = (int)left; u < Math.Min(w, Math.Ceiling(right)); u++)
                    {
                        double part = tall * (Math.Min(right, u + 1) - Math.Max(left, u));
                        total += part;
                        for (int c = 0; c < 4; c++) sum[c] += from[(v * w + u) * 4 + c] * part;
                    }
                }
                for (int c = 0; c < 4; c++) to[(y * width + x) * 4 + c] = (byte)Math.Round(sum[c] / total);
            }
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, to, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, int start, int lines, byte[] bits, int[] info, int usage);
    [DllImport("user32.dll")] private static extern uint GetDpiForSystem();

    /// <summary>
    /// İkonları arayüzü bekletmeden ayrı bir iş parçacığında okuyup önbelleğe alır (Kabuk çağrıları STA ister).
    /// <paramref name="ready"/> her ikon için o iş parçacığında çağrılır; ikonlar dondurulmuş olduğu için paylaşılabilir.
    /// </summary>
    public static void LoadInBackground(IReadOnlyList<string> names, Action<string, BitmapSource?> ready, bool warmOnly = false)
    {
        var thread = new Thread(() =>
        {
            foreach (var name in names)
            {
                try
                {
                    if (warmOnly)
                    {
                        if (!Warm.ContainsKey(name))
                            Warm.TryAdd(name, Load(name) is { } icon ? PackedIcon.Pack(icon) : null);
                    }
                    else ready(name, Get(name));
                }
                catch (Exception ex)
                {
                    Core.Logger.Error($"İkon okunamadı: {name}", ex);
                }
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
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
            // GetObject yukarıdan aşağı küçük resimleri de "alttan yukarı" bildirir; satır sırasını GetDIBits doğru verir.
            var header = new int[266];
            (header[0], header[1], header[2], header[3]) = (40, width, -height, 1 | 32 << 16);
            var screen = GetDC(IntPtr.Zero);
            var read = GetDIBits(screen, handle, 0, height, pixels, header, 0);
            ReleaseDC(IntPtr.Zero, screen);
            if (read == 0) return null;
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

    private static readonly bool Plates = Environment.OSVersion.Version.Build < 22000;
    private const string AppsFolder = @"shell:AppsFolder\";

    /// <summary>
    /// Windows 10, mağaza uygulamalarının simgesini renkli bir karenin ortasında küçük verir. Paketin içindeki
    /// zeminsiz (unplated) resim varsa o kullanılır; yoksa null.
    /// </summary>
    internal static BitmapSource? Unplated(string parsingName)
    {
        if (!parsingName.StartsWith(AppsFolder, StringComparison.OrdinalIgnoreCase) || !parsingName.Contains('!')) return null;
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            var item = shell.NameSpace("shell:AppsFolder")?.ParseName(parsingName[AppsFolder.Length..]);
            if (item is null) return null;
            if (item.ExtendedProperty("System.AppUserModel.PackageInstallPath") is not string folder ||
                item.ExtendedProperty("System.Tile.SmallLogoPath") is not string logo) return null;
            var full = Path.Combine(folder, logo);
            var assets = Path.GetDirectoryName(full)!;
            if (!Directory.Exists(assets)) return null;
            var files = Directory.GetFiles(assets, Path.GetFileNameWithoutExtension(full) + ".*.png");
            if (PickUnplated(files, Core.ThemeService.Light) is not { } file) return null;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(file);
            image.EndInit();
            var source = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
            int width = source.PixelWidth, height = source.PixelHeight;
            var pixels = new byte[width * height * 4];
            source.CopyPixels(pixels, width * 4, 0);
            var bitmap = Normalize(width, height, pixels, Content(pixels, width, height, out _));
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            Core.Logger.Error("Zeminsiz simge okunamadı: " + parsingName, ex);
            return null;
        }
    }

    /// <summary>128 pikselden küçük olmayan en küçük boyut, yoksa en büyüğü. Açık temada koyu çizimli olan yeğlenir.</summary>
    internal static string? PickUnplated(IReadOnlyList<string> files, bool light)
    {
        foreach (var form in light ? new[] { "altform-lightunplated", "altform-unplated" } : new[] { "altform-unplated" })
        {
            var sized = files
                .Select(f => (File: f, Name: Path.GetFileName(f).ToLowerInvariant()))
                .Where(f => f.Name.Contains(form) && !f.Name.Contains("contrast"))
                .Select(f => (f.File, Size: int.TryParse(Regex.Match(f.Name, @"targetsize-(\d+)").Groups[1].Value, out var size) ? size : 0))
                .Where(f => f.Size >= 32)
                .OrderBy(f => f.Size < 128)
                .ThenBy(f => f.Size < 128 ? -f.Size : f.Size)
                .ToList();
            if (sized.Count > 0) return sized[0].File;
        }
        return null;
    }

    private static BitmapSource? Load(string parsingName, int size = 128) // 128 px her ölçekte yeter; 256 dört kat bellek ister.
    {
        if (Plates && Unplated(parsingName) is { } flat) return flat;

        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out var factory) != 0) return null;

        var handle = IntPtr.Zero;
        byte[]? pixels = null;
        try
        {
            const int biggerSizeOk = 0x1, iconOnly = 0x4;
            if (factory.GetImage(new NativeSize { Width = size, Height = size }, biggerSizeOk | iconOnly, out handle) != 0) return null;

            // CreateBitmapSourceFromHBitmap saydamlığı kaybettiği için pikselleri doğrudan okuyoruz.
            if (GetObject(handle, Marshal.SizeOf<DibSection>(), out var dib) == 0 || dib.Bits == IntPtr.Zero || dib.BitsPixel != 32)
                return null;
            int width = dib.Width, height = dib.Height, stride = width * 4;
            pixels = ArrayPool<byte>.Shared.Rent(checked(stride * height));
            bool bottomUp = dib.HeaderHeight > 0;
            for (int row = 0; row < height; row++)
                Marshal.Copy(dib.Bits + (bottomUp ? height - 1 - row : row) * stride, pixels, row * stride, stride);

            var content = Content(pixels, width, height, out bool framed);
            // Büyük ikonu olmayan programlarda Windows küçük ikonu çerçeveli boş bir alanın ortasına koyar;
            // daha küçük boyut istemek ikonun kendisini verir.
            if (framed && size > 48) return Load(parsingName, 48);

            var bitmap = Normalize(width, height, pixels, content);
            bitmap.Freeze();
            return bitmap;
        }
        finally
        {
            if (pixels != null) ArrayPool<byte>.Shared.Return(pixels);
            if (handle != IntPtr.Zero) DeleteObject(handle);
            Marshal.ReleaseComObject(factory);
        }
    }

    /// <summary>
    /// İkonun dolu kısmı (Pbgra32 pikseller). Yalnızca kenarda ince bir çerçeve ve ortada küçük bir resim varsa
    /// <paramref name="framed"/> doğru olur ve çerçeve sayılmaz. Tamamen boşsa boş dikdörtgen döner.
    /// </summary>
    public static Int32Rect Content(byte[] pixels, int width, int height, out bool framed)
    {
        Int32Rect Bounds(int inset)
        {
            int left = width, top = height, right = -1, bottom = -1;
            for (int y = inset; y < height - inset; y++)
                for (int x = inset; x < width - inset; x++)
                {
                    if (pixels[(y * width + x) * 4 + 3] <= 16) continue; // Soluk gölgeler sınır sayılmaz.
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
            return right < 0 ? Int32Rect.Empty : new Int32Rect(left, top, right - left + 1, bottom - top + 1);
        }

        var outer = Bounds(0);
        var inner = Bounds(Math.Max(1, Math.Min(width, height) / 32));
        framed = outer.Width > width * 9 / 10 && outer.Height > height * 9 / 10
                 && inner.Width > 0 && inner.Width <= width / 2 && inner.Height <= height / 2;
        return framed ? inner : outer;
    }

    /// <summary>
    /// İkonların kenar boşlukları birbirinden çok farklı; hepsi Dock'ta aynı büyüklükte görünsün diye
    /// saydam kenarlar kırpılır ve dolu kısım kare bir alana ortalanır.
    /// </summary>
    private static BitmapSource Normalize(int width, int height, byte[] pixels, Int32Rect area)
    {
        if (area.Width == 0) return BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        int left = area.X, top = area.Y;

        int contentWidth = area.Width, contentHeight = area.Height;
        int content = Math.Max(contentWidth, contentHeight);
        int side = content + 2 * Math.Max(1, content / 32);
        int length = checked(side * side * 4);
        var square = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            Array.Clear(square, 0, length);
            int offsetX = (side - contentWidth) / 2, offsetY = (side - contentHeight) / 2;
            for (int y = 0; y < contentHeight; y++)
                Buffer.BlockCopy(pixels, ((top + y) * width + left) * 4, square, ((offsetY + y) * side + offsetX) * 4, contentWidth * 4);
            return BitmapSource.Create(side, side, 96, 96, PixelFormats.Pbgra32, null, square, side * 4);
        }
        finally { ArrayPool<byte>.Shared.Return(square); }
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

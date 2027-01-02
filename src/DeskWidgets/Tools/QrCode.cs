using System.Text;
using System.Windows;
using System.Windows.Media;

namespace DeskWidgets.Tools;

/// <summary>
/// Küçük bir QR üretici: bayt kipi, M düzeltme, sürüm 1–6 (en çok 106 bayt; yerel bağlantılar için yeter).
/// ponytail: maske hep 0 (kurala uygun, her okuyucu okur); daha uzun metin gerekirse sürüm 7+ sürüm bilgisi de ister.
/// </summary>
internal static class QrCode
{
    // Sürüm 1–6, M: blok sayısı, blok başına veri ve düzeltme baytı.
    private static readonly (int Blocks, int Data, int Check)[] Versions = { (1, 16, 10), (1, 28, 16), (1, 44, 26), (2, 32, 18), (2, 43, 24), (4, 27, 16) };

    /// <summary>true = koyu kare; [satır, sütun].</summary>
    public static bool[,] Encode(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        int version = Array.FindIndex(Versions, v => bytes.Length + 2 <= v.Blocks * v.Data) + 1;
        if (version == 0) throw new ArgumentException("QR için metin çok uzun.", nameof(text));
        var (blocks, data, check) = Versions[version - 1];

        var bits = new List<bool>();
        void Put(int value, int length) { for (int i = length - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); }
        Put(4, 4); Put(bytes.Length, 8);
        foreach (var b in bytes) Put(b, 8);
        Put(0, Math.Min(4, blocks * data * 8 - bits.Count));
        while (bits.Count % 8 != 0) bits.Add(false);
        for (int pad = 0xEC; bits.Count < blocks * data * 8; pad ^= 0xEC ^ 0x11) Put(pad, 8);
        var words = new byte[blocks * data];
        for (int i = 0; i < bits.Count; i++) if (bits[i]) words[i / 8] |= (byte)(0x80 >> i % 8);

        // Bloklar bayt bayt sıralanır: önce veri, sonra düzeltme.
        var checks = Enumerable.Range(0, blocks).Select(b => Correction(words.AsSpan(b * data, data), check)).ToArray();
        var stream = new List<byte>();
        for (int i = 0; i < data; i++) for (int b = 0; b < blocks; b++) stream.Add(words[b * data + i]);
        for (int i = 0; i < check; i++) for (int b = 0; b < blocks; b++) stream.Add(checks[b][i]);

        int size = 17 + version * 4;
        var dark = new bool[size, size];
        var fixedCell = new bool[size, size];
        void Set(int x, int y, bool value) { dark[y, x] = value; fixedCell[y, x] = true; }

        for (int i = 0; i < size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        void Square(int cx, int cy, int radius, Func<int, bool> filled)
        {
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                    if (cx + dx >= 0 && cx + dx < size && cy + dy >= 0 && cy + dy < size)
                        Set(cx + dx, cy + dy, filled(Math.Max(Math.Abs(dx), Math.Abs(dy))));
        }
        foreach (var (x, y) in new[] { (3, 3), (size - 4, 3), (3, size - 4) }) Square(x, y, 4, d => d != 2 && d != 4);
        if (version > 1) Square(size - 7, size - 7, 2, d => d != 1);

        // Biçim bilgisi: M + maske 0 = 0x5412.
        bool Format(int i) => (0x5412 >> i & 1) != 0;
        for (int i = 0; i <= 5; i++) Set(8, i, Format(i));
        Set(8, 7, Format(6)); Set(8, 8, Format(7)); Set(7, 8, Format(8));
        for (int i = 9; i < 15; i++) Set(14 - i, 8, Format(i));
        for (int i = 0; i < 8; i++) Set(size - 1 - i, 8, Format(i));
        for (int i = 8; i < 15; i++) Set(8, size - 15 + i, Format(i));
        Set(8, size - 8, true);

        // Veri sağ alttan ikişer sütunla yukarı-aşağı dolaşır.
        int bit = 0;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int step = 0; step < size; step++)
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j, y = ((right + 1) & 2) == 0 ? size - 1 - step : step;
                    if (fixedCell[y, x]) continue;
                    bool value = bit < stream.Count * 8 && (stream[bit / 8] & 0x80 >> bit % 8) != 0;
                    bit++;
                    dark[y, x] = value ^ ((x + y) % 2 == 0);
                }
        }
        return dark;
    }

    /// <summary>Beyaz zemin ve dört kare boşlukla çizim; koyu temada da okunur.</summary>
    public static DrawingImage Draw(string text)
    {
        var cells = Encode(text);
        int size = cells.GetLength(0);
        var squares = new GeometryGroup();
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (cells[y, x]) squares.Children.Add(new RectangleGeometry(new Rect(x + 4, y + 4, 1, 1)));
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, size + 8, size + 8))));
        drawing.Children.Add(new GeometryDrawing(Brushes.Black, null, squares));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    private static byte Multiply(int a, int b)
    {
        int product = 0;
        for (; b > 0; b >>= 1)
        {
            if ((b & 1) != 0) product ^= a;
            a <<= 1;
            if (a > 255) a ^= 0x11D;
        }
        return (byte)product;
    }

    /// <summary>Reed–Solomon düzeltme baytları.</summary>
    private static byte[] Correction(ReadOnlySpan<byte> data, int count)
    {
        var generator = new byte[count];
        generator[count - 1] = 1;
        int root = 1;
        for (int i = 0; i < count; i++)
        {
            for (int j = 0; j < count; j++)
                generator[j] = (byte)(Multiply(generator[j], root) ^ (j + 1 < count ? generator[j + 1] : 0));
            root = Multiply(root, 2);
        }
        var rest = new byte[count];
        foreach (var value in data)
        {
            int factor = value ^ rest[0];
            Array.Copy(rest, 1, rest, 0, count - 1);
            rest[count - 1] = 0;
            for (int j = 0; j < count; j++) rest[j] ^= Multiply(generator[j], factor);
        }
        return rest;
    }
}

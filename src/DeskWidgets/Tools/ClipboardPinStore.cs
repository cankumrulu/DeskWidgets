using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media.Imaging;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

internal sealed class ClipboardPinStore(string folder)
{
    internal const int MaximumFileBytes = 13 * 1024 * 1024;
    private const int MaximumPlainBytes = 12 * 1024 * 1024, MaximumImageBytes = 2 * 1024 * 1024;
    internal string FilePath => Path.Combine(folder, "clipboard-pins.bin");
    private sealed class Document { public string Format { get; set; } = "DeskWidgets.ClipboardPins"; public int Version { get; set; } = 1; public List<SavedClip> Items { get; set; } = new(); }
    private sealed class SavedClip { public ClipKind Kind { get; set; } public string Text { get; set; } = ""; public string Source { get; set; } = ""; public DateTime UtcTime { get; set; } public byte[]? Image { get; set; } }
    internal void Delete() { if (File.Exists(FilePath)) File.Delete(FilePath); }
    internal void Save(IReadOnlyList<ClipItem> items)
    {
        var pinned = items.Where(item => item.Pinned).ToArray();
        if (pinned.Length == 0) { Delete(); return; }
        if (pinned.Length > 50) throw new InvalidDataException(L.T("Çok fazla sabit kayıt."));
        var document = new Document();
        long estimatedBytes = 0;
        foreach (var item in pinned)
        {
            byte[]? image = null;
            if (item.Kind == ClipKind.Image)
            {
                if (item.Image is null || (long)item.Image.PixelWidth * item.Image.PixelHeight > 6_000_000) throw new InvalidDataException(L.T("Resim çok büyük."));
                using var stream = new MemoryStream(); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(item.Image)); encoder.Save(stream);
                if (stream.Length > MaximumImageBytes) throw new InvalidDataException(L.T("Kalıcı resim en fazla 2 MB olabilir.")); image = stream.ToArray();
            }
            document.Items.Add(new SavedClip { Kind = item.Kind, Text = item.Text, Image = image, Source = item.SourceApp, UtcTime = item.Time.ToUniversalTime() });
            estimatedBytes += image is null ? item.Text.Length * 6L + 512 : (image.Length * 4L / 3) + 512;
            if (estimatedBytes > MaximumPlainBytes) throw new InvalidDataException(L.T("Kalıcı pano toplam sınırı aşıldı."));
        }
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(document);
        try
        {
            if (plain.Length > MaximumPlainBytes) throw new InvalidDataException(L.T("Kalıcı pano toplam sınırı aşıldı."));
            byte[] encrypted = ClipboardProtection.Protect(plain);
            Directory.CreateDirectory(folder);
            string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                { stream.Write(encrypted); stream.Flush(true); }
                File.Move(temp, FilePath, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
    internal IReadOnlyList<ClipItem> Load()
    {
        if (!File.Exists(FilePath)) return Array.Empty<ClipItem>();
        using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumFileBytes) throw new InvalidDataException(L.T("Pano dosyası çok büyük."));
        using var buffer = new MemoryStream(); stream.CopyTo(buffer);
        byte[] plain = ClipboardProtection.Unprotect(buffer.ToArray());
        try
        {
            if (plain.Length > MaximumPlainBytes) throw new InvalidDataException(L.T("Pano dosyası çok büyük."));
            var doc = JsonSerializer.Deserialize<Document>(plain) ?? throw new InvalidDataException();
            if (doc.Format != "DeskWidgets.ClipboardPins" || doc.Version != 1 || doc.Items is null || doc.Items.Count > 50) throw new InvalidDataException();
            var result = new List<ClipItem>();
            foreach (var saved in doc.Items)
            {
                if (saved is null || saved.Text is null || saved.Text.Length > 20_000 || saved.Source is null || saved.Source.Length > 100 ||
                    saved.Kind is < ClipKind.Text or > ClipKind.Image) throw new InvalidDataException();
                BitmapSource? image = null;
                if (saved.Kind == ClipKind.Image)
                {
                    var png = saved.Image;
                    if (png is null || png.Length < 24 || png.Length > MaximumImageBytes || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) throw new InvalidDataException();
                    int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4));
                    if (width <= 0 || height <= 0 || (long)width * height > 6_000_000) throw new InvalidDataException();
                    using var source = new MemoryStream(png); image = BitmapDecoder.Create(source, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0]; image.Freeze();
                }
                else if (string.IsNullOrWhiteSpace(saved.Text)) throw new InvalidDataException();
                result.Add(new ClipItem { Kind = saved.Kind, Text = saved.Text, Image = image, SourceApp = saved.Source,
                    Key = image is null ? "t:" + saved.Text : "i:" + ClipboardHistoryService.Fingerprint(image), Pinned = true, Time = DateTime.SpecifyKind(saved.UtcTime, DateTimeKind.Utc).ToLocalTime() });
            }
            return result.DistinctBy(item => item.Key).ToArray();
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}

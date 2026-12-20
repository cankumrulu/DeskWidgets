namespace DeskWidgets.Tools;

/// <summary>Komut kutusundaki "çevir …": seçili resimleri, seçim yoksa en son resmi dönüştürür.</summary>
public static class ConvertCommand
{
    /// <summary>Yapılabilecek bir dönüştürme; Run yeni dosyaların yollarını verir, kaynaklara dokunmaz.</summary>
    public sealed record Option(string Title, Func<List<string>> Run);

    private static IEnumerable<string> Folders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        return new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Path.Combine(home, "Downloads"),
            pictures, Path.Combine(pictures, "DeskWidgets"), Path.Combine(pictures, "Screenshots"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
        };
    }

    /// <summary>Klasörlerdeki (alt klasörsüz) en son değişen resim (ya da <paramref name="wanted"/> türü); yoksa null.</summary>
    public static string? Latest(IEnumerable<string>? folders = null, Func<string, bool>? wanted = null) => (folders ?? Folders())
        .Where(Directory.Exists)
        .SelectMany(folder =>
        {
            try { return new DirectoryInfo(folder).EnumerateFiles().Where(f => (wanted ?? FileConverter.IsImage)(f.FullName)).ToList(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new List<FileInfo>(); }
        })
        .OrderByDescending(f => f.LastWriteTimeUtc)
        .FirstOrDefault()?.FullName;

    /// <summary>"png", "jpg", "pdf", "küçült [boyut]"; boş ya da yarım yazıda uyan bütün seçenekler.</summary>
    public static List<Option> Options(string argument, IReadOnlyList<string> images, int quality)
    {
        var words = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var kind = words.Length > 0 ? words[0].ToLowerInvariant() : "";
        int side = words.Length > 1 && int.TryParse(words[1], out var n) && n is >= 16 and <= 20000 ? n : 1920;
        var what = images.Count == 1 ? Path.GetFileName(images[0]) : $"{images.Count} resim";
        List<string> Each(ImageKind to, int max) => images.Select(p => FileConverter.ConvertImage(p, to, max, quality)).OfType<string>().ToList();

        var all = new (string Word, Option Option)[]
        {
            ("png", new Option($"PNG'ye çevir: {what}", () => Each(ImageKind.Png, 0))),
            ("jpg", new Option($"JPG'ye çevir: {what}", () => Each(ImageKind.Jpg, 0))),
            ("pdf", new Option($"PDF yap: {what}", () => FileConverter.ToPdf(images, quality: quality) is { } pdf ? new() { pdf } : new())),
            ("küçült", new Option($"Küçült ({side} px): {what}", () => Each(ImageKind.Jpg, side))),
        };
        if (images.Count == 0) return new();
        return all.Where(o => o.Word.StartsWith(kind, StringComparison.Ordinal) || (kind == "jpeg" && o.Word == "jpg")).Select(o => o.Option).ToList();
    }
}

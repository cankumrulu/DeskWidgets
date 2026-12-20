using System.Globalization;
using System.Text;

namespace DeskWidgets.Core;

public sealed class FileEntry
{
    private readonly string _folder;

    public FileEntry(string name, string path, bool isFolder, DateTime modified)
        : this(modified, System.IO.Path.GetDirectoryName(path) ?? "", name, isFolder)
    {
    }

    private FileEntry(DateTime modified, string folder, string name, bool isFolder)
    {
        _folder = folder;
        Name = name;
        IsFolder = isFolder;
        Modified = modified;
        var folded = FileIndex.Fold(name);
        Folded = folded == name ? name : folded; // Aynıysa ikinci bir kopya tutulmaz.
    }

    /// <summary>Aynı klasördeki girdiler klasör yolunu paylaşır; yüz binlerce dosyada bellek buradan kazanılır.</summary>
    public static FileEntry In(string folder, string name, bool isFolder, DateTime modified) => new(modified, folder, name, isFolder);

    public string Name { get; }
    public string Path => System.IO.Path.Join(_folder, Name);
    public bool IsFolder { get; }
    public DateTime Modified { get; }
    /// <summary>Aksansız küçük harfli ad; taramada bir kez hesaplanır, her aramada tekrar hesaplanmaz.</summary>
    public string Folded { get; }
}

/// <summary>
/// Komut kutusundaki dosya arama: kullanıcının kendi klasörlerini (Masaüstü, Belgeler, İndirilenler, Resimler,
/// Videolar, Müzik) arka planda tarar ve ada göre arar. Yalnızca dosya adı ve yolu tutulur; içerik okunmaz.
/// </summary>
public static class FileIndex
{
    private const int MaxEntries = 200_000;
    private const int MaxDepth = 8;
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);
    private static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", ".git", ".vs", "bin", "obj", "__pycache__", ".gradle", "$RECYCLE.BIN", "AppData",
    };

    private static Task<IReadOnlyList<FileEntry>>? _load;
    private static DateTime _loadedAt;

    /// <summary>Dizin hazırsa verir; eskimişse arka planda yeniler (arayüzü bekletmez).</summary>
    public static Task<IReadOnlyList<FileEntry>> GetAsync()
    {
        if (_load is null || (_load.IsCompleted && DateTime.UtcNow - _loadedAt > MaxAge))
        {
            _loadedAt = DateTime.UtcNow;
            _load = Task.Run(Scan);
        }
        return _load;
    }

    /// <summary>Tarama bitmişse sonuçlar; bitmediyse boş (komut kutusu beklemesin).</summary>
    public static IReadOnlyList<FileEntry> Ready => _load is { IsCompletedSuccessfully: true } done ? done.Result : Array.Empty<FileEntry>();

    private static IReadOnlyList<FileEntry> Scan()
    {
        var entries = new List<FileEntry>();
        var roots = new[]
        {
            Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic,
        }.Select(Environment.GetFolderPath).ToList();
        roots.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));

        foreach (var root in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                Walk(root, 0, entries);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Error($"Klasör taranamadı: {root}", ex);
            }
        }
        return entries;
    }

    private static void Walk(string folder, int depth, List<FileEntry> entries)
    {
        if (entries.Count >= MaxEntries) return;
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        foreach (var info in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
        {
            if (entries.Count >= MaxEntries) return;
            var isFolder = info.Attributes.HasFlag(FileAttributes.Directory);
            if (isFolder && (SkippedFolders.Contains(info.Name) || info.Attributes.HasFlag(FileAttributes.ReparsePoint))) continue;
            entries.Add(FileEntry.In(folder, info.Name, isFolder, info.LastWriteTime));
            if (isFolder && depth < MaxDepth) Walk(info.FullName, depth + 1, entries);
        }
    }

    /// <summary>
    /// Ada göre arar. Kelimelerin hepsi adın içinde geçmeli (sırası önemsiz); Türkçe karakterler yazılmasa da bulunur
    /// ("rapor" → "Rapor.docx", "sinav" → "Sınav notları.pdf"). Adı aramayla başlayanlar önde, sonra yenilere göre.
    /// </summary>
    public static IReadOnlyList<FileEntry> Search(IEnumerable<FileEntry> entries, string query, int take)
    {
        var words = Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return Array.Empty<FileEntry>();

        return entries
            .Select(e => (Entry: e, Name: e.Folded))
            .Where(x => words.All(w => x.Name.Contains(w, StringComparison.Ordinal)))
            .OrderByDescending(x => x.Name.StartsWith(words[0], StringComparison.Ordinal))
            .ThenBy(x => x.Name.Length > 40 ? 1 : 0)
            .ThenByDescending(x => x.Entry.Modified)
            .Take(take)
            .Select(x => x.Entry)
            .ToList();
    }

    /// <summary>Küçük harfe ve aksansız biçime çevirir: ı→i, ş→s, ğ→g, ü→u, ö→o, ç→c.</summary>
    public static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(ch switch { 'ı' or 'İ' or 'I' => 'i', _ => char.ToLowerInvariant(ch) });
        }
        return sb.ToString();
    }
}

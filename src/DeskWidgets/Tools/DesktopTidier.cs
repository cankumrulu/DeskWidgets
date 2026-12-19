using System.Text.Json;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

public sealed record TidyItem(string Path, string Folder);

public sealed record TidyMove(string From, string To);

/// <summary>
/// Bir klasördeki (masaüstü) dosyaları türlerine göre alt klasörlere taşır. Hiçbir şeyi silmez,
/// var olanın üstüne yazmaz, klasörlere dokunmaz ve son toplama geri alınabilir.
/// </summary>
public sealed class DesktopTidier
{
    private static readonly (string Folder, string[] Extensions)[] Categories =
    {
        ("Resimler", new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".svg", ".ico", ".tif", ".tiff", ".psd" }),
        ("Videolar", new[] { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v" }),
        ("Müzik", new[] { ".mp3", ".wav", ".flac", ".m4a", ".ogg", ".aac", ".wma" }),
        ("Belgeler", new[] { ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".rtf", ".odt", ".ods", ".csv", ".epub" }),
        ("Arşivler", new[] { ".zip", ".rar", ".7z", ".tar", ".gz", ".iso" }),
        ("Programlar", new[] { ".exe", ".msi", ".msix", ".appx", ".apk" }),
        ("Kod", new[] { ".cs", ".py", ".js", ".ts", ".html", ".css", ".json", ".xml", ".yml", ".yaml", ".php", ".java", ".cpp", ".c", ".h", ".sql", ".sh", ".ps1", ".bat", ".cmd" }),
    };

    private static readonly string[] Shortcuts = { ".lnk", ".url" };

    /// <summary>Taşınırsa bir programı ya da yarım indirmeyi bozabilecek dosyalar.</summary>
    private static readonly string[] Untouchable = { ".dll", ".sys", ".ini", ".tmp", ".crdownload", ".part", ".partial" };

    /// <summary>Düzen klasörlerinin toplandığı tek üst klasör; masaüstü dağılmasın diye her şey bunun içine girer.</summary>
    public const string CollectionFolder = "_Toplananlar";

    /// <summary>Daha önce başka adla açılmış klasörler yeniden kullanılsın (ör. eski "Kodlar", "Kurulumlar").</summary>
    private static readonly Dictionary<string, string[]> Aliases = new()
    {
        ["Kod"] = new[] { "Kodlar" },
        ["Programlar"] = new[] { "Kurulumlar" },
    };

    private readonly string _root;
    private readonly string _target;
    private readonly string _log;

    /// <param name="collection">Düzen klasörlerinin içine konacağı üst klasör; boş verilirse doğrudan <paramref name="root"/> altına.</param>
    public DesktopTidier(string? root = null, string? log = null, string collection = CollectionFolder)
    {
        _root = root ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        _target = collection.Length == 0 ? _root : Path.Combine(_root, collection);
        _log = log ?? Path.Combine(SettingsStore.Folder, "tidy-undo.json");
    }

    public bool CanUndo => File.Exists(_log);

    public List<TidyItem> Plan(bool includeShortcuts)
    {
        var items = new List<TidyItem>();
        foreach (var file in new DirectoryInfo(_root).GetFiles())
        {
            var extension = file.Extension.ToLowerInvariant();
            if ((file.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
            if (file.Name.StartsWith("~$") || Untouchable.Contains(extension)) continue;

            string folder;
            if (Shortcuts.Contains(extension))
            {
                if (!includeShortcuts) continue;
                folder = "Kısayollar";
            }
            else folder = Categories.FirstOrDefault(c => c.Extensions.Contains(extension)).Folder ?? "Diğer";

            items.Add(new TidyItem(file.FullName, folder));
        }
        return items;
    }

    /// <summary>
    /// Tek dosyayı taşır ve <paramref name="moves"/> listesine ekler; açık ya da kilitli dosya yerinde kalır.
    /// </summary>
    public bool Move(TidyItem item, List<TidyMove> moves)
    {
        try
        {
            var folder = Resolve(item.Folder);
            Directory.CreateDirectory(folder);
            var target = FreeName(Path.Combine(folder, Path.GetFileName(item.Path)));
            File.Move(item.Path, target);
            moves.Add(new TidyMove(item.Path, target));
            // Her taşımadan sonra yaz: yarıda kapanırsa da geri alınabilsin.
            File.WriteAllText(_log, JsonSerializer.Serialize(moves));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Error($"Toplanamadı: {item.Path}", ex);
            return false;
        }
    }

    /// <summary>Hedefte aynı kategori için zaten bir klasör varsa (harf/aksan farkı ya da eski ad) onu kullanır.</summary>
    private string Resolve(string category)
    {
        if (Directory.Exists(_target))
        {
            var wanted = new HashSet<string>(new[] { category }.Concat(Aliases.GetValueOrDefault(category) ?? Array.Empty<string>()).Select(FileIndex.Fold));
            foreach (var existing in Directory.EnumerateDirectories(_target))
                if (wanted.Contains(FileIndex.Fold(Path.GetFileName(existing)))) return existing;
        }
        return Path.Combine(_target, category);
    }

    /// <summary>Son toplamayı geri alır; geri konan dosya sayısını döndürür.</summary>
    public int Undo()
    {
        if (!CanUndo) return 0;
        var moves = JsonSerializer.Deserialize<List<TidyMove>>(File.ReadAllText(_log)) ?? new();
        var left = new List<TidyMove>();
        int restored = 0;
        foreach (var move in moves)
        {
            if (!File.Exists(move.To)) continue; // Kullanıcı bu arada taşımış ya da silmiş.
            try
            {
                File.Move(move.To, FreeName(move.From));
                restored++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Error($"Geri alınamadı: {move.To}", ex);
                left.Add(move);
            }
        }

        // Boş kalan düzen klasörlerini kaldır (içinde bir şey varsa dokunma).
        foreach (var folder in moves.Select(m => Path.GetDirectoryName(m.To)!).Distinct())
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder);

        if (left.Count == 0) File.Delete(_log);
        else File.WriteAllText(_log, JsonSerializer.Serialize(left));
        return restored;
    }

    /// <summary>Aynı adlı dosya varsa "ad (2).uzantı" kullanır.</summary>
    private static string FreeName(string path)
    {
        var candidate = path;
        for (int i = 2; File.Exists(candidate) || Directory.Exists(candidate); i++)
            candidate = Path.Combine(Path.GetDirectoryName(path)!,
                $"{Path.GetFileNameWithoutExtension(path)} ({i}){Path.GetExtension(path)}");
        return candidate;
    }
}

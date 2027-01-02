using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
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
    private static Task<Catalog>? _preload;
    private static DateTime _loadedAt;

    // Only the UI dispatcher starts scans. Keep the startup scan packed until
    // a search surface opens. Never publish a partially inflated catalog.
    internal static Task Preload()
    {
        if (_load != null) return _load;
        if (_preload != null) return _preload;
        _loadedAt = DateTime.UtcNow;
        return _preload = Task.Run(() => Scan(true));
    }

    /// <summary>Dizin hazırsa verir; eskimişse arka planda yeniler (arayüzü bekletmez).</summary>
    public static Task<IReadOnlyList<FileEntry>> GetAsync()
    {
        if (_preload is { } pending)
        {
            _preload = null;
            if (!pending.IsCompleted || DateTime.UtcNow - _loadedAt <= MaxAge)
                return _load = Task.Run<IReadOnlyList<FileEntry>>(async () =>
                {
                    var catalog = await pending.ConfigureAwait(false);
                    catalog.Expand();
                    return catalog;
                });
        }
        if (_load is null || (_load.IsCompleted && DateTime.UtcNow - _loadedAt > MaxAge))
        {
            _loadedAt = DateTime.UtcNow;
            _load = Task.Run<IReadOnlyList<FileEntry>>(() => Scan(false));
        }
        return _load;
    }

    /// <summary>Tarama bitmişse sonuçlar; bitmediyse boş (komut kutusu beklemesin).</summary>
    public static IReadOnlyList<FileEntry> Ready => _load is { IsCompletedSuccessfully: true } done ? done.Result : Array.Empty<FileEntry>();

    private static Catalog Scan(bool pack)
    {
        var entries = new Catalog(pack);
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
                Walk(root, 0, entries, entries.Folder(root));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Error($"Klasör taranamadı: {root}", ex);
            }
        }
        entries.Finish();
        return entries;
    }

    // Store names in contiguous blocks. Only search hits need public FileEntry objects.
    internal sealed class Catalog : IReadOnlyList<FileEntry>
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
        private readonly record struct Row(int Offset, ushort Length, short FoldLength, int Folder, DateTime Modified);
        private const short CaseMask = -2;
        private const int Block = 2048;
        private const int Page = 32768;
        private readonly List<Row[]> _rows = new();
        private readonly List<byte[]> _names = new();
        private readonly List<string> _roots = new();
        private readonly List<byte[]> _packedRows = new();
        private readonly List<byte[]> _packedNames = new();
        private bool _packing;
        internal Catalog(bool pack = false) => _packing = pack;

        // Reuse one scratch block per stream while walking the directory tree.
        private static byte[] Pack(Span<byte> source)
        {
            Span<byte> buffer = stackalloc byte[BrotliEncoder.GetMaxCompressedLength(source.Length)];
            if (!BrotliEncoder.TryCompress(source, buffer, out int size, 1, 16))
                throw new InvalidOperationException("Index compression failed");
            return buffer[..size].ToArray();
        }

        internal void Finish()
        {
            if (!_packing || Count == 0) return;
            _packedRows.Add(Pack(MemoryMarshal.AsBytes(_rows[0].AsSpan())));
            _packedNames.Add(Pack(_names[0]));
            _rows.Clear();
            _names.Clear();
        }

        internal void Expand()
        {
            static void Decode(byte[] block, Span<byte> destination)
            {
                if (!BrotliDecoder.TryDecompress(block, destination, out int size) || size != destination.Length)
                    throw new InvalidDataException("Invalid index block");
            }
            foreach (var block in _packedRows)
            {
                var rows = new Row[Block];
                Decode(block, MemoryMarshal.AsBytes(rows.AsSpan()));
                _rows.Add(rows);
            }
            foreach (var block in _packedNames)
            {
                var page = new byte[Page];
                Decode(block, page);
                _names.Add(page);
            }
            _packedRows.Clear();
            _packedNames.Clear();
            _packing = false;
        }
        private int _next;
        public int Count { get; private set; }

        internal int Folder(string path)
        {
            _roots.Add(path);
            return MaxEntries + _roots.Count - 1;
        }

        internal void Add(int folder, ReadOnlySpan<char> name, bool directory, DateTime modified)
        {
            // Most names are ASCII. Avoid temporary strings and normalization buffers for them.
            Span<char> lower = stackalloc char[Math.Min(256, name.Length)];
            if (name.Length <= lower.Length && System.Text.Ascii.IsValid(name))
            {
                System.Text.Ascii.ToLower(name, lower, out _);
                Append(folder, name, lower, directory, modified);
            }
            else Append(folder, name, Fold(name.ToString()), directory, modified);
        }

        private void Append(int folder, ReadOnlySpan<char> name, ReadOnlySpan<char> folded, bool directory, DateTime modified)
        {
            bool same = name.SequenceEqual(folded);
            int original = Encoding.UTF8.GetByteCount(name);
            // Search the lower-case bytes directly. Mixed-case ASCII needs just
            // one extra bit per character to reconstruct the exact original path.
            bool masked = !same && original == name.Length && original <= 256 && folded.Length == original;
            int normalized = same ? 0 : masked ? (original + 7) / 8 : Encoding.UTF8.GetByteCount(folded);
            int length = original + normalized;
            if (_names.Count == 0 || _next + length > Page)
            {
                if (_packing && _names.Count != 0)
                {
                    _packedNames.Add(Pack(_names[0]));
                    Array.Clear(_names[0]);
                }
                else _names.Add(new byte[Page]);
                _next = 0;
            }
            var target = _names[^1].AsSpan(_next, length);
            Encoding.UTF8.GetBytes(masked ? folded : name, target);
            if (masked)
            {
                for (int i = 0; i < original; i++)
                    if (folded[i] != name[i]) target[original + i / 8] |= (byte)(1 << (i % 8));
            }
            else if (!same) Encoding.UTF8.GetBytes(folded, target[original..]);
            if (Count % Block == 0)
            {
                if (_packing && _rows.Count != 0)
                {
                    _packedRows.Add(Pack(MemoryMarshal.AsBytes(_rows[0].AsSpan())));
                    Array.Clear(_rows[0]);
                }
                else _rows.Add(new Row[Block]);
            }
            _rows[^1][Count % Block] = new Row((_packedNames.Count + _names.Count - 1) * Page + _next, checked((ushort)original),
                checked((short)(same ? -1 : masked ? CaseMask : normalized)), directory ? ~folder : folder, modified);
            _next += length;
            Count++;
        }

        private ref readonly Row At(int index) => ref _rows[index / Block][index % Block];

        // Directory rows precede their children. Only roots need absolute paths.
        private string ParentPath(int folder)
        {
            if (folder >= MaxEntries) return _roots[folder - MaxEntries];
            ref readonly var row = ref At(folder);
            return Path.Join(ParentPath(~row.Folder), Original(row));
        }

        private string Original(in Row row)
        {
            var page = _names[row.Offset / Page];
            int offset = row.Offset % Page;
            if (row.FoldLength != CaseMask) return Encoding.UTF8.GetString(page, offset, row.Length);
            return string.Create(row.Length, (page, offset), static (chars, state) =>
            {
                var bytes = state.page.AsSpan(state.offset);
                for (int i = 0; i < chars.Length; i++)
                    chars[i] = (char)(bytes[i] - (((bytes[chars.Length + i / 8] >> (i % 8)) & 1) << 5));
            });
        }

        public FileEntry this[int index]
        {
            get
            {
                if ((uint)index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
                ref readonly var item = ref At(index);
                var name = Original(item);
                return FileEntry.In(ParentPath(item.Folder < 0 ? ~item.Folder : item.Folder), name, item.Folder < 0, item.Modified);
            }
        }

        public IEnumerator<FileEntry> GetEnumerator()
        {
            for (int i = 0; i < Count; i++) yield return this[i];
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

        internal IReadOnlyList<FileEntry> Find(string[] words, int take)
        {
            // Same stable ordering as Search, without sorting or allocating every match.
            var best = new List<(int Index, int Rank, DateTime Modified)>(take);
            var encoded = words.Select(Encoding.UTF8.GetBytes).ToArray();
            for (int i = 0; i < Count; i++)
            {
                ref readonly var item = ref At(i);
                ReadOnlySpan<byte> name = _names[item.Offset / Page].AsSpan(item.Offset % Page +
                    (item.FoldLength < 0 ? 0 : item.Length), item.FoldLength < 0 ? item.Length : item.FoldLength);
                bool match = true;
                foreach (var word in encoded)
                    if (name.IndexOf(word) < 0) { match = false; break; }
                if (!match) continue;
                int rank = (name.StartsWith(encoded[0]) ? 0 : 2) +
                    (name.Length > 40 && Encoding.UTF8.GetCharCount(name) > 40 ? 1 : 0);
                int pos = best.Count;
                while (pos > 0)
                {
                    var previous = best[pos - 1];
                    if (previous.Rank < rank || previous.Rank == rank && previous.Modified >= item.Modified) break;
                    pos--;
                }
                if (pos == take) continue;
                if (best.Count == take) best.RemoveAt(take - 1);
                best.Insert(pos, (i, rank, item.Modified));
            }
            return best.Select(item => this[item.Index]).ToArray();
        }
    }

    private static void Walk(string folder, int depth, Catalog entries, int parent)
    {
        if (entries.Count >= MaxEntries) return;
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        var children = new System.IO.Enumeration.FileSystemEnumerable<string?>(folder,
            (ref System.IO.Enumeration.FileSystemEntry info) =>
            {
                if (entries.Count >= MaxEntries) return null;
                bool directory = info.IsDirectory;
                if (directory && ((info.Attributes & FileAttributes.ReparsePoint) != 0 || SkippedFolders.Contains(info.FileName.ToString())))
                    return null;
                entries.Add(parent, info.FileName, directory, info.LastWriteTimeUtc.LocalDateTime);
                return directory && depth < MaxDepth ? info.ToFullPath() : null;
            }, options);
        foreach (var child in children)
        {
            if (entries.Count >= MaxEntries) break;
            if (child != null) Walk(child, depth + 1, entries, entries.Count - 1);
        }
    }

    /// <summary>
    /// Ada göre arar. Kelimelerin hepsi adın içinde geçmeli (sırası önemsiz); Türkçe karakterler yazılmasa da bulunur
    /// ("rapor" → "Rapor.docx", "sinav" → "Sınav notları.pdf"). Adı aramayla başlayanlar önde, sonra yenilere göre.
    /// </summary>
    public static IReadOnlyList<FileEntry> Search(IEnumerable<FileEntry> entries, string query, int take)
    {
        var words = Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || take <= 0) return Array.Empty<FileEntry>();
        if (entries is Catalog catalog && take <= 100) return catalog.Find(words, take);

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

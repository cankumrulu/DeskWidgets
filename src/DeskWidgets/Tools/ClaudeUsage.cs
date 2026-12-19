using System.Text;
using System.Text.Json;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Claude'un cevap başına kaydettiği token kullanımı (bilgisayardaki oturum kayıtlarından).</summary>
public sealed record UsageEntry(DateTime Time, string Key, long Input, long Output, long CacheWrite, long CacheRead)
{
    /// <summary>Limite sayılan işlem: girdi + çıktı + önbelleğe yazma. Önbellekten okuma ayrıca gösterilir (çok ucuzdur).</summary>
    public long Work => Input + Output + CacheWrite;
}

/// <param name="Start">Oturum (5 saatlik blok) başlangıcı; yerel saat.</param>
public sealed record UsageBlock(DateTime Start, DateTime End, long Work, long CacheRead, int Messages);

public sealed record UsageSnapshot(UsageBlock? Session, long WeekWork, long TodayWork, long[] DailyWork, DateTime? LastMessage, int Files)
{
    public static readonly UsageSnapshot Empty = new(null, 0, 0, new long[7], null, 0);
}

/// <summary>
/// Claude Code ve Claude masaüstü uygulamasının yerel kayıtlarını (~/.claude/projects/**/*.jsonl) okuyup 5 saatlik oturum
/// ve 7 günlük kullanımı hesaplar. Yalnızca sayılar ve zamanlar okunur; konuşma içeriğine bakılmaz, hiçbir şey dışarı gönderilmez.
/// Kayıtlar yüzlerce MB olabilir: yalnızca son 8 günde değişen dosyalar taranır ve her yenilemede yalnızca eklenen kısım okunur.
/// </summary>
public sealed class ClaudeUsage
{
    public static readonly TimeSpan SessionLength = TimeSpan.FromHours(5);
    private static readonly TimeSpan Keep = TimeSpan.FromDays(8);

    private readonly string _root;
    private readonly Dictionary<string, long> _offsets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, UsageEntry> _entries = new();
    private readonly object _lock = new();

    public ClaudeUsage(string? root = null)
    {
        var config = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        _root = root ?? Path.Combine(string.IsNullOrWhiteSpace(config) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude") : config, "projects");
    }

    public bool Available => Directory.Exists(_root);

    /// <summary>Yeni satırları okur ve güncel özeti verir. Yavaş olabilir (ilk seferde); arka planda çağır.</summary>
    public UsageSnapshot Read(DateTime? now = null)
    {
        var clock = now ?? DateTime.Now;
        int files = 0;
        lock (_lock)
        {
            if (Directory.Exists(_root))
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
                foreach (var file in new DirectoryInfo(_root).EnumerateFiles("*.jsonl", options))
                {
                    if (clock - file.LastWriteTime > Keep) continue;
                    files++;
                    try
                    {
                        ReadNewLines(file);
                    }
                    catch (IOException ex)
                    {
                        Logger.Error($"Kullanım kaydı okunamadı: {file.Name}", ex);
                    }
                }
            }
            foreach (var old in _entries.Where(e => clock.ToUniversalTime() - e.Value.Time > Keep).Select(e => e.Key).ToList()) _entries.Remove(old);
            return Summarize(_entries.Values, clock) with { Files = files };
        }
    }

    private void ReadNewLines(FileInfo file)
    {
        _offsets.TryGetValue(file.FullName, out var offset);
        if (file.Length < offset) offset = 0; // Dosya yeniden yazılmış.
        if (file.Length == offset) return;

        using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Seek(offset, SeekOrigin.Begin);
        var pending = new MemoryStream();
        var buffer = new byte[1 << 16];
        long consumed = offset;
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            int start = 0;
            for (int i = 0; i < read; i++)
            {
                if (buffer[i] != (byte)'\n') continue;
                pending.Write(buffer, start, i - start);
                Handle(pending);
                consumed += pending.Length + 1;
                pending.SetLength(0);
                start = i + 1;
            }
            pending.Write(buffer, start, read - start); // Yarım kalan satır: bir sonraki yenilemede tamamlanır.
        }
        _offsets[file.FullName] = consumed;
    }

    private void Handle(MemoryStream line)
    {
        // Çoğu satır kullanım içermez (araç çıktıları, kullanıcı mesajları); JSON'a girmeden elenir.
        var span = line.GetBuffer().AsSpan(0, (int)line.Length);
        if (span.IndexOf("\"output_tokens\""u8) < 0) return;
        if (ParseLine(Encoding.UTF8.GetString(span)) is not { } entry) return;
        if (_entries.TryGetValue(entry.Key, out var existing) && existing.Output >= entry.Output) return;
        _entries[entry.Key] = entry; // Akış sırasında aynı cevap birkaç kez yazılır; en tamamı kalır.
    }

    /// <summary>Bir kayıt satırını çözer; kullanım içermeyen ya da yapay (synthetic) satırlar için null.</summary>
    public static UsageEntry? ParseLine(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object) return null;
            if (!message.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object) return null;
            if (message.TryGetProperty("model", out var model) && model.GetString() is "<synthetic>") return null;
            if (!root.TryGetProperty("timestamp", out var stamp) || !DateTime.TryParse(stamp.GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var time)) return null;

            string id = message.TryGetProperty("id", out var messageId) ? messageId.GetString() ?? "" : "";
            string request = root.TryGetProperty("requestId", out var requestId) ? requestId.GetString() ?? "" : "";
            string key = id.Length + request.Length > 0 ? $"{id}:{request}" : root.TryGetProperty("uuid", out var uuid) ? uuid.GetString() ?? "" : "";
            if (key.Length == 0) return null;

            static long Number(JsonElement parent, string name) => parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt64() : 0;
            return new UsageEntry(time, key, Number(usage, "input_tokens"), Number(usage, "output_tokens"),
                Number(usage, "cache_creation_input_tokens"), Number(usage, "cache_read_input_tokens"));
        }
        catch (JsonException)
        {
            return null; // Yarım yazılmış ya da bozuk satır.
        }
    }

    /// <summary>
    /// 5 saatlik oturum bloklarını kurar: blok, ilk cevabın saatinden (saat başına yuvarlanarak) 5 saat sürer; blok bitince ya da
    /// iki cevap arası 5 saati geçince yenisi başlar. Şu an içinde olunan blok varsa "oturum" odur.
    /// </summary>
    public static UsageSnapshot Summarize(IEnumerable<UsageEntry> entries, DateTime now)
    {
        var ordered = entries.OrderBy(e => e.Time).ToList();
        UsageBlock? session = null;
        DateTime blockStart = default, blockEnd = default, last = default;
        long work = 0, cache = 0;
        int count = 0;

        void Close()
        {
            if (count == 0) return;
            var block = new UsageBlock(blockStart.ToLocalTime(), blockEnd.ToLocalTime(), work, cache, count);
            session = block.End > now && now.ToUniversalTime() - last < SessionLength ? block : null;
        }
        foreach (var e in ordered)
        {
            if (count == 0 || e.Time >= blockEnd || e.Time - last >= SessionLength)
            {
                Close();
                blockStart = new DateTime(e.Time.Year, e.Time.Month, e.Time.Day, e.Time.Hour, 0, 0, DateTimeKind.Utc);
                blockEnd = blockStart + SessionLength;
                work = cache = 0;
                count = 0;
            }
            work += e.Work;
            cache += e.CacheRead;
            count++;
            last = e.Time;
        }
        Close();

        var utcNow = now.ToUniversalTime();
        var daily = new long[7];
        long week = 0, today = 0;
        foreach (var e in ordered)
        {
            if (utcNow - e.Time > TimeSpan.FromDays(7)) continue;
            week += e.Work;
            int daysAgo = (now.Date - e.Time.ToLocalTime().Date).Days;
            if (daysAgo is >= 0 and < 7) daily[6 - daysAgo] += e.Work;
            if (daysAgo == 0) today += e.Work;
        }
        return new UsageSnapshot(session, week, today, daily, ordered.Count > 0 ? ordered[^1].Time.ToLocalTime() : null, 0);
    }

    /// <summary>1 234 → "1,2K"; 15 600 000 → "15,6M".</summary>
    public static string Short(long value) => value switch
    {
        >= 1_000_000_000 => $"{value / 1e9:0.#}B",
        >= 1_000_000 => $"{value / 1e6:0.#}M",
        >= 1_000 => $"{value / 1e3:0.#}K",
        _ => value.ToString(),
    };

    /// <summary>"2s 39d" ya da "45d".</summary>
    public static string Remaining(TimeSpan span)
    {
        if (span <= TimeSpan.Zero) return "bitti";
        return span.TotalHours >= 1 ? $"{(int)span.TotalHours}s {span.Minutes}d" : $"{Math.Max(1, span.Minutes)}d";
    }
}

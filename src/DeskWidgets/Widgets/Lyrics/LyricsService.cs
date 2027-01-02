using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DeskWidgets.Core;

using DeskWidgets.Widgets.NowPlaying;

namespace DeskWidgets.Widgets.Lyrics;

public sealed record LyricLine(TimeSpan Time, string Text);

/// <summary>Synced doluysa zaman damgalı, değilse Plain (düz metin) kullanılır.</summary>
public sealed record LyricsResult(IReadOnlyList<LyricLine> Synced, string Plain, bool Instrumental);

/// <summary>LRCLIB (https://lrclib.net) istemcisi — ücretsiz, API anahtarı gerektirmez.</summary>
public static class LyricsService
{
    /// <summary>Süresi bundan fazla farklı olan kayıtların zaman damgaları güvenilmez sayılır.</summary>
    private const double SyncToleranceSeconds = 4;

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DeskWidgets/0.1");
        return client;
    }

    private sealed record Candidate(double Duration, string Synced, string Plain, bool Instrumental);

    private static readonly ConcurrentDictionary<string, LyricsResult> Memory = new();
    private static readonly string CacheFolder = Path.Combine(SettingsStore.Folder, "lyrics");

    /// <summary>
    /// Bulunamazsa null döner; ağ hatasında istisna fırlatır.
    /// Bulunan sözler diskte saklanır; refresh önbelleği atlar.
    /// </summary>
    public static async Task<LyricsResult?> FindAsync(string title, string artist, TimeSpan duration,
        CancellationToken ct = default, bool refresh = false)
    {
        var key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{title}|{artist}|{(int)duration.TotalSeconds}")));
        if (!refresh && ReadCache(key) is { } cached) return cached;

        var watch = Stopwatch.StartNew();
        var result = await FetchAsync(title, artist, duration, ct);
        if (watch.Elapsed.TotalSeconds > 3)
            Logger.Error($"Şarkı sözü araması yavaş: {watch.Elapsed.TotalSeconds:0.0} sn");

        if (result is not null) WriteCache(key, result);
        return result;
    }

    // Klipli sürümlerde giriş uzun olabiliyor: kullanıcının şarkı başına yaptığı hizalama (ms).
    private static readonly string SyncFile = Path.Combine(CacheFolder, "sync.json");
    private static Dictionary<string, int>? _sync;

    private static Dictionary<string, int> Syncs()
    {
        if (_sync is not null) return _sync;
        try
        {
            if (File.Exists(SyncFile))
                _sync = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(SyncFile));
        }
        catch (Exception ex) { Logger.Error("Söz hizalaması okunamadı", ex); }
        return _sync ??= new();
    }

    private static string SyncKey(MediaSnapshot track) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{track.SourceId}|{track.Title}|{track.Artist}")));

    public static TimeSpan Sync(MediaSnapshot track) =>
        TimeSpan.FromMilliseconds(Syncs().GetValueOrDefault(SyncKey(track)));

    public static void SetSync(MediaSnapshot track, TimeSpan shift)
    {
        Syncs()[SyncKey(track)] = (int)shift.TotalMilliseconds;
        try
        {
            Directory.CreateDirectory(CacheFolder);
            File.WriteAllText(SyncFile, JsonSerializer.Serialize(_sync));
        }
        catch (Exception ex) { Logger.Error("Söz hizalaması yazılamadı", ex); }
    }

    private static LyricsResult? ReadCache(string key)
    {
        if (Memory.TryGetValue(key, out var result)) return result;
        try
        {
            var path = Path.Combine(CacheFolder, key + ".json");
            if (!File.Exists(path)) return null;
            result = JsonSerializer.Deserialize<LyricsResult>(File.ReadAllText(path));
            if (result is not null) Memory[key] = result;
            return result;
        }
        catch (Exception ex)
        {
            Logger.Error("Söz önbelleği okunamadı", ex);
            return null;
        }
    }

    private static void WriteCache(string key, LyricsResult result)
    {
        Memory[key] = result;
        try
        {
            Directory.CreateDirectory(CacheFolder);
            File.WriteAllText(Path.Combine(CacheFolder, key + ".json"), JsonSerializer.Serialize(result));
        }
        catch (Exception ex)
        {
            Logger.Error("Söz önbelleği yazılamadı", ex);
        }
    }

    private static async Task<LyricsResult?> FetchAsync(string title, string artist, TimeSpan duration, CancellationToken ct)
    {
        var track = CleanTitle(title);
        var exact = $"track_name={Uri.EscapeDataString(track)}&artist_name={Uri.EscapeDataString(artist)}";

        // Birebir eşleşme küçük ve hızlı, arama büyük ve yavaş: ikisini birden başlat.
        using var searchCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var search = SearchAsync(exact, searchCts.Token);
        if (duration > TimeSpan.Zero && await GetSyncedAsync($"{exact}&duration={(int)duration.TotalSeconds}", ct) is { } quick)
        {
            searchCts.Cancel();
            _ = search.ContinueWith(t => t.Exception, TaskScheduler.Default); // İptal hatasını yut.
            return quick;
        }
        var candidates = await search;

        // Tarayıcıdaki videolarda sanatçı alanı kanal adı olabiliyor; serbest aramayı dene.
        if (candidates.Count == 0)
        {
            var query = track.Contains(" - ") ? track : $"{artist} {track}";
            candidates = await SearchAsync($"q={Uri.EscapeDataString(query.Trim())}", ct);
        }

        return Pick(candidates, duration.TotalSeconds);
    }

    /// <summary>Zaman damgalı birebir kayıt; yoksa ya da istek başarısızsa null (arama devreye girer).</summary>
    private static async Task<LyricsResult?> GetSyncedAsync(string query, CancellationToken ct)
    {
        try
        {
            using var response = await Http.GetAsync($"https://lrclib.net/api/get?{query}", ct);
            if (!response.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var lines = ParseLrc(Text(doc.RootElement, "syncedLyrics"));
            return lines.Count > 0 ? new LyricsResult(lines, Text(doc.RootElement, "plainLyrics"), false) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            return null;
        }
    }

    private static async Task<List<Candidate>> SearchAsync(string query, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await Http.GetStringAsync($"https://lrclib.net/api/search?{query}", ct));
        return doc.RootElement.EnumerateArray().Select(e => new Candidate(
            e.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? d.GetDouble() : 0,
            Text(e, "syncedLyrics"),
            Text(e, "plainLyrics"),
            e.TryGetProperty("instrumental", out var i) && i.ValueKind == JsonValueKind.True)).ToList();
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static LyricsResult? Pick(List<Candidate> candidates, double seconds)
    {
        // Süresi en yakın kayıt önce gelsin.
        var ordered = candidates.OrderBy(c => seconds > 0 ? Math.Abs(c.Duration - seconds) : 0).ToList();

        var synced = ordered.FirstOrDefault(c =>
            c.Synced.Length > 0 && (seconds <= 0 || Math.Abs(c.Duration - seconds) <= SyncToleranceSeconds));
        if (synced is not null)
        {
            var lines = ParseLrc(synced.Synced);
            if (lines.Count > 0) return new LyricsResult(lines, synced.Plain, false);
        }

        var plain = ordered.FirstOrDefault(c => c.Plain.Length > 0);
        if (plain is not null) return new LyricsResult(Array.Empty<LyricLine>(), plain.Plain, false);

        return ordered.Any(c => c.Instrumental) ? new LyricsResult(Array.Empty<LyricLine>(), "", true) : null;
    }

    /// <summary>"(Official Video)", "- Remastered 2011" gibi aramayı bozan ekleri atar.</summary>
    private static string CleanTitle(string title)
    {
        var cleaned = Regex.Replace(title,
            @"\s*[\(\[][^\)\]]*(official|video|audio|lyric|remaster|klip|feat\.|ft\.)[^\)\]]*[\)\]]",
            "", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"\s+-\s+[^-]*remaster[^-]*$", "", RegexOptions.IgnoreCase).Trim();
        return cleaned.Length > 0 ? cleaned : title;
    }

    /// <summary>"[01:23.45] söz" biçimindeki satırları okur; bir satırda birden çok damga olabilir.</summary>
    private static List<LyricLine> ParseLrc(string lrc)
    {
        var lines = new List<LyricLine>();
        foreach (var raw in lrc.Split('\n'))
        {
            var stamps = Regex.Matches(raw, @"\[(\d+):(\d+(?:\.\d+)?)\]");
            if (stamps.Count == 0) continue;

            var last = stamps[^1];
            var text = raw[(last.Index + last.Length)..].Trim();
            foreach (Match stamp in stamps)
            {
                var time = TimeSpan.FromMinutes(int.Parse(stamp.Groups[1].Value, CultureInfo.InvariantCulture)) +
                           TimeSpan.FromSeconds(double.Parse(stamp.Groups[2].Value, CultureInfo.InvariantCulture));
                lines.Add(new LyricLine(time, text));
            }
        }
        return lines.OrderBy(l => l.Time).ToList();
    }
}

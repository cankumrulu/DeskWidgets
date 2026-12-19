using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Hesabın gerçek limit yüzdelerini Anthropic'ten okur (Claude ayarlarındaki "Kullanım" sayfasının verisi).
/// Claude Code'un giriş belirtecini ~/.claude/.credentials.json'dan yalnızca okur; hiçbir yere kaydetmez, günlüğe yazmaz,
/// yalnızca api.anthropic.com'a gönderir. Adres belgelenmemiş olduğundan değişebilir; hata olursa sessizce eski değer kalır.
/// </summary>
public static class AccountUsage
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private const string Url = "https://api.anthropic.com/api/oauth/usage";

    /// <summary>Son durumun kısa açıklaması (belirteç yok, süresi dolmuş, ağ hatası…); yalnızca arayüzde gösterilir.</summary>
    public static string? Problem { get; private set; }

    /// <summary>Sunucu "çok sık" (429) dediyse bu zamana kadar sorulmaz.</summary>
    private static DateTime _notBefore;

    /// <summary>Son başarılı yanıt; uygulama yeniden açılınca ve sunucu geçici reddedince bununla devam edilir. Belirteç içermez.</summary>
    private static string CachePath => Path.Combine(SettingsStore.Folder, "claude-account.json");

    public static RateLimitSnapshot? ReadCache()
    {
        try
        {
            return File.Exists(CachePath) ? RateLimits.Parse(File.ReadAllText(CachePath), DateTime.Now, File.GetLastWriteTime(CachePath)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public static async Task<RateLimitSnapshot?> FetchAsync()
    {
        if (DateTime.Now < _notBefore)
        {
            Problem ??= "Sorgu sınırına takıldı; biraz sonra yeniden denenecek.";
            return null;
        }
        try
        {
            var token = ReadToken(out var expired);
            if (token is null) { Problem = "Claude Code girişi bulunamadı."; return null; }
            if (expired) { Problem = "Claude Code oturumunun süresi dolmuş. Claude Code'da oturumu yenile."; return null; }

            using var request = new HttpRequestMessage(HttpMethod.Get, Url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("anthropic-beta", "oauth-2025-04-20");
            request.Headers.UserAgent.ParseAdd("DeskWidgets");
            using var response = await Http.SendAsync(request);
            if ((int)response.StatusCode == 429)
            {
                var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(10);
                _notBefore = DateTime.Now + (wait < TimeSpan.FromMinutes(5) ? TimeSpan.FromMinutes(5) : wait);
                Problem = "Sorgu sınırına takıldı; son bilinen değer gösteriliyor.";
                return null;
            }
            if (!response.IsSuccessStatusCode) { Problem = $"Kullanım sorgusu reddedildi ({(int)response.StatusCode})."; return null; }
            var body = await response.Content.ReadAsStringAsync();
            var snapshot = RateLimits.Parse(body, DateTime.Now, DateTime.Now);
            if (snapshot is not null)
            {
                try { Directory.CreateDirectory(SettingsStore.Folder); File.WriteAllText(CachePath, body); }
                catch (IOException) { }
            }
            Problem = snapshot is null ? "Yanıtta limit bilgisi yok (adres değişmiş olabilir)." : null;
            return snapshot;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or JsonException)
        {
            Problem = "Kullanım sorgulanamadı (bağlantı?).";
            Logger.Error("Hesap kullanımı alınamadı: " + ex.GetType().Name, null);
            return null;
        }
    }

    private static string? ReadToken(out bool expired)
    {
        expired = false;
        var dir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        var path = Path.Combine(string.IsNullOrWhiteSpace(dir) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude") : dir, ".credentials.json");
        if (!File.Exists(path)) return null;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (!doc.RootElement.TryGetProperty("claudeAiOauth", out var oauth)) return null;
        if (oauth.TryGetProperty("expiresAt", out var expires) && expires.ValueKind == JsonValueKind.Number)
            expired = DateTimeOffset.FromUnixTimeMilliseconds(expires.GetInt64()) <= DateTimeOffset.UtcNow;
        return oauth.TryGetProperty("accessToken", out var token) ? token.GetString() : null;
    }
}

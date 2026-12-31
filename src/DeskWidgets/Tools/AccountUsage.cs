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
    internal static UsageIssue Issue { get; private set; }

    /// <summary>Sunucu "çok sık" (429) dediyse bu zamana kadar sorulmaz.</summary>
    private static DateTime _notBefore;
    public static DateTime? NextAttempt => _notBefore > DateTime.Now ? _notBefore : null;

    private static string CredentialsPath
    {
        get
        {
            var dir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            return Path.Combine(string.IsNullOrWhiteSpace(dir)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude") : dir, ".credentials.json");
        }
    }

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
            Issue = UsageIssue.RateLimited;
            Problem ??= "Sorgu sınırına takıldı; biraz sonra yeniden denenecek.";
            return null;
        }
        try
        {
            var (token, expired) = await ReadTokenAsync(CredentialsPath, ClaudeTokenRefresh.RefreshAsync);
            if (token is null) { Issue = UsageIssue.LoginRequired; Problem = "Claude Code'da giriş yap; kullanım otomatik alınacak."; return null; }
            if (expired) { Issue = UsageIssue.ExpiredLogin; Problem = "Claude Code oturumu yenilenemedi. Claude Code'da yeniden giriş yap."; return null; }

            using var request = new HttpRequestMessage(HttpMethod.Get, Url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("anthropic-beta", "oauth-2025-04-20");
            request.Headers.UserAgent.ParseAdd("DeskWidgets");
            using var response = await Http.SendAsync(request);
            if ((int)response.StatusCode == 429)
            {
                var wait = response.Headers.RetryAfter?.Delta ??
                    (response.Headers.RetryAfter?.Date is { } retryAt ? retryAt - DateTimeOffset.Now : TimeSpan.FromMinutes(10));
                _notBefore = DateTime.Now + (wait < TimeSpan.FromMinutes(5) ? TimeSpan.FromMinutes(5) : wait);
                Problem = "Sorgu sınırına takıldı; son bilinen değer gösteriliyor.";
                Issue = UsageIssue.RateLimited;
                return null;
            }
            if (!response.IsSuccessStatusCode)
            {
                Issue = (int)response.StatusCode is 401 or 403 ? UsageIssue.LoginRequired : UsageIssue.Rejected;
                Problem = Issue == UsageIssue.LoginRequired ? "Claude Code'da yeniden giriş yap." : L.F($"Kullanım sorgusu reddedildi ({(int)response.StatusCode}).");
                return null;
            }
            var body = await response.Content.ReadAsStringAsync();
            var snapshot = RateLimits.Parse(body, DateTime.Now, DateTime.Now);
            if (snapshot is not null)
            {
                try { Directory.CreateDirectory(SettingsStore.Folder); File.WriteAllText(CachePath, body); }
                catch (IOException) { }
            }
            Problem = snapshot is null ? "Yanıtta limit bilgisi yok (adres değişmiş olabilir)." : null;
            Issue = snapshot is null ? UsageIssue.NoData : UsageIssue.None;
            return snapshot;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException or JsonException)
        {
            Problem = "Kullanım sorgulanamadı (bağlantı?).";
            Issue = ex is TaskCanceledException ? UsageIssue.Timeout : UsageIssue.Network;
            Logger.Error("Hesap kullanımı alınamadı: " + ex.GetType().Name, null);
            return null;
        }
    }

    internal static async Task<(string? Token, bool Expired)> ReadTokenAsync(string path, Func<Task> renew)
    {
        var token = ReadToken(path, out bool expired, out bool canRefresh);
        if (token is not null && expired && canRefresh)
        {
            await renew();
            token = ReadToken(path, out expired, out _);
        }
        return (token, expired);
    }

    private static string? ReadToken(string path, out bool expired, out bool canRefresh)
    {
        expired = false;
        canRefresh = false;
        if (!File.Exists(path)) return null;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (doc.RootElement.ValueKind != JsonValueKind.Object ||
            !doc.RootElement.TryGetProperty("claudeAiOauth", out var oauth) || oauth.ValueKind != JsonValueKind.Object) return null;
        canRefresh = oauth.TryGetProperty("refreshToken", out var refresh) &&
            refresh.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(refresh.GetString());
        if (oauth.TryGetProperty("expiresAt", out var expires) && expires.ValueKind == JsonValueKind.Number)
            expired = !expires.TryGetInt64(out var milliseconds) || milliseconds <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return oauth.TryGetProperty("accessToken", out var token) && token.ValueKind == JsonValueKind.String ? token.GetString() : null;
    }
}

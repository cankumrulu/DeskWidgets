using System.Text.Json;
using DeskWidgets.Core;
using DeskWidgets.Tools;

internal static class UsageTests
{
    public static void Run(Action<string, bool, string> verify)
    {
        string root = Path.Combine(Path.GetTempPath(), "dw-usage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "credentials.json");
            int renewed = 0;
            void Write(bool expired, bool refresh = true) => File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                claudeAiOauth = new { accessToken = expired ? "test-expired" : "test-valid",
                    refreshToken = refresh ? "test-refresh" : "", expiresAt = DateTimeOffset.UtcNow.AddHours(expired ? -1 : 1).ToUnixTimeMilliseconds() }
            }));
            Task Renew() { renewed++; Write(false); return Task.CompletedTask; }
            Write(true);
            var result = AccountUsage.ReadTokenAsync(path, Renew).GetAwaiter().GetResult();
            verify("Claude: süresi dolan oturum yenilenir ve dosya tekrar okunur", renewed == 1 && !result.Expired && result.Token == "test-valid", "");
            AccountUsage.ReadTokenAsync(path, Renew).GetAwaiter().GetResult();
            verify("Claude: geçerli oturum gereksiz yenilenmez", renewed == 1, "");
            Write(true, false);
            result = AccountUsage.ReadTokenAsync(path, Renew).GetAwaiter().GetResult();
            verify("Claude: yenileme bilgisi olmayan oturum zorlanmaz", renewed == 1 && result.Expired, "");
            Write(true);
            result = AccountUsage.ReadTokenAsync(path, () => Task.CompletedTask).GetAwaiter().GetResult();
            verify("Claude: başarısız yenileme geçerli sayılmaz", result.Expired, "");
            File.WriteAllText(path, "{\"claudeAiOauth\":null}");
            result = AccountUsage.ReadTokenAsync(path, Renew).GetAwaiter().GetResult();
            verify("Claude: boş giriş kaydı güvenle ele alınır", result.Token is null && renewed == 1, "");
            File.Delete(path);
            result = AccountUsage.ReadTokenAsync(path, Renew).GetAwaiter().GetResult();
            verify("Claude: giriş yoksa yenileme çalışmaz", result.Token is null && renewed == 1, "");
        }
        finally { Directory.Delete(root, true); }
        var now = new DateTime(2026, 12, 23, 18, 0, 0);
        verify("Limit kartı: gün ve saat kalan süre", UsageDetailsView.Countdown(now.AddDays(2).AddHours(3), now) == "2 gün 3 saat kaldı", "");
        verify("Limit kartı: saat ve dakika kalan süre", UsageDetailsView.Countdown(now.AddHours(2).AddMinutes(7), now) == "2 saat 7 dk kaldı", "");
        verify("Limit kartı: saniyelik kalan süre", UsageDetailsView.Countdown(now.AddSeconds(65), now) == "1 dk 5 sn kaldı", "");
        verify("Limit kartı: bitmiş dönemde negatif süre gösterilmez", UsageDetailsView.Countdown(now, now) == "Yeni dönem bilgisi bekleniyor.", "");
    }
}

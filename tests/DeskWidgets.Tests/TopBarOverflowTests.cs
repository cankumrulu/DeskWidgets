using System.Text.Json;
using DeskWidgets.Core;
using DeskWidgets.Tools;

internal static class TopBarOverflowTests
{
    public static void Run(Action<string, bool, string> verify)
    {
        var items = new[] { new BarWidth("title", 180), new BarWidth("claude", 120), new BarWidth("codex", 100), new BarWidth("clock", 70) };
        verify("Üst çubuk: alan yeterliyse taşma düğmesi gerekmez", TopBarOverflowPolicy.Fit(570, 100, items, 36).Count == 0, "");
        verify("Üst çubuk: önce pencere başlığı taşınır", TopBarOverflowPolicy.Fit(500, 100, items, 36).SetEquals(new[] { "title" }), "");
        verify("Üst çubuk: dar alanda kota kartları menüye taşınır, saat kalır", TopBarOverflowPolicy.Fit(280, 100, items, 36).SetEquals(new[] { "title", "claude", "codex" }), "");
        verify("Üst çubuk: çok dar alanda tüm ikincil öğeler taşınabilir", TopBarOverflowPolicy.Fit(200, 100, items, 36).Count == 4, "");
        verify("Üst çubuk: gelecekteki bir öğe de güvenle taşınır", TopBarOverflowPolicy.Fit(200, 50, new[] { new BarWidth("future", 500) }, 36).Contains("future"), "");
        foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
        {
            var hidden = TopBarOverflowPolicy.Fit(640 / scale, 100, items, 36);
            double visible = 100 + items.Where(item => !hidden.Contains(item.Key)).Sum(item => item.Width) + (hidden.Count > 0 ? 36 : 0);
            verify($"Üst çubuk: {scale:P0} ölçekte görünür öğeler bütçeye sığar", visible <= 640 / scale, "");
        }
        var now = new DateTime(2026, 12, 24, 12, 0, 0);
        var snapshot = new RateLimitSnapshot(new(42, now.AddHours(2)), new(19, now.AddDays(2)), now);
        UsageProviderStatus State(UsageIssue issue = UsageIssue.None, bool refresh = false, RateLimitSnapshot? data = null, DateTime? retry = null) =>
            UsageProviderStatus.Create(data ?? snapshot, issue, issue == UsageIssue.None ? null : "Test açıklaması", refresh, now, TimeSpan.FromMinutes(5), retry);
        var ready = State();
        verify("Kota durumu: güncel veri açıkça bağlı olarak gösterilir", ready.Connection == UsageConnection.Ready && ready.Label.Contains("güncel"), "");
        verify("Kota durumu: yenileme sırasında önceki yüzdeler korunur", State(refresh: true).BarText("Claude", snapshot, now, false).Contains("%42") && State(refresh: true).Connection == UsageConnection.Updating, "");
        verify("Kota durumu: oturum hatası eski veriyi bağlı göstermez", State(UsageIssue.LoginRequired).Connection == UsageConnection.LoginRequired && State(UsageIssue.LoginRequired).Detail.Contains("Son bilinen"), "");
        verify("Kota durumu: eksik CLI ve ağ hatası ayrılır", State(UsageIssue.MissingCli).Connection == UsageConnection.MissingCli && State(UsageIssue.Network).Connection == UsageConnection.Offline, "");
        verify("Kota durumu: zaman aşımı bağlantı sorunu olarak gösterilir", State(UsageIssue.Timeout).Connection == UsageConnection.Offline, "");
        verify("Kota durumu: sorgu bekleme saati saklanır", State(UsageIssue.RateLimited, retry: now.AddMinutes(10)).NextAttempt == now.AddMinutes(10), "");
        verify("Kota durumu: eski veri açıkça işaretlenir", State(data: snapshot with { Updated = now.AddMinutes(-10) }).Connection == UsageConnection.Stale, "");
        var expired = new RateLimitSnapshot(new(99, now.AddMinutes(-1)), null, now.AddHours(-1));
        var waiting = State(data: expired);
        verify("Kota durumu: süresi bitmiş yüzde gösterilmez", !waiting.HasCurrentData && waiting.Connection == UsageConnection.Waiting && !waiting.BarText("Codex", expired, now, false).Contains("99"), "");
        verify("Kota durumu: dar biçimde haftalık değer ayrıntı kartında kalır", ready.BarText("Claude", snapshot, now, true) == "Claude %42" && ready.BarText("Claude", snapshot, now, false).Contains("hafta %19"), "");
        verify("Kota durumu: yalnızca haftalık veri varsa dar biçimde de görünür", ready.BarText("Claude", snapshot with { Session = null }, now, true).Contains("hafta %19"), "");
        verify("Kota durumu: hata belirsiz yıldız yerine yazıyla gösterilir", State(UsageIssue.LoginRequired).BarText("Claude", snapshot, now, false).Contains("giriş yap") && !State(UsageIssue.LoginRequired).BarText("Claude", snapshot, now, false).Contains('*'), "");
        using var auth = JsonDocument.Parse("{\"error\":{\"message\":\"Not logged in\"}}");
        using var limited = JsonDocument.Parse("{\"error\":{\"message\":\"rate limit exceeded\"}}");
        using var other = JsonDocument.Parse("{\"error\":{\"message\":\"unknown problem\"}}");
        verify("Codex durumu: oturum, sorgu sınırı ve diğer yanıt hataları ayrılır", CodexUsage.ClassifyError(auth.RootElement) == UsageIssue.LoginRequired && CodexUsage.ClassifyError(limited.RootElement) == UsageIssue.RateLimited && CodexUsage.ClassifyError(other.RootElement) == UsageIssue.Rejected, "");
        var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var claude = typeof(UsageService).GetField("_accountReading", flags)!;
        var codex = typeof(UsageService).GetField("_nextCodexRefresh", flags)!;
        var previousClaude = claude.GetValue(null); var previousCodex = codex.GetValue(null);
        try
        {
            claude.SetValue(null, true); codex.SetValue(null, DateTime.MinValue);
            verify("Kota durumu: Claude sorgusu Codex'i meşgul göstermez", UsageService.ProviderStatus(false).Refreshing && !UsageService.ProviderStatus(true).Refreshing, "");
            claude.SetValue(null, false); codex.SetValue(null, DateTime.MaxValue);
            verify("Kota durumu: Codex sorgusu Claude'u meşgul göstermez", !UsageService.ProviderStatus(false).Refreshing && UsageService.ProviderStatus(true).Refreshing, "");
        }
        finally { claude.SetValue(null, previousClaude); codex.SetValue(null, previousCodex); }
    }
}

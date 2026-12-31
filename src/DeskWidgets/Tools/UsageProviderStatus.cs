namespace DeskWidgets.Tools;

internal enum UsageIssue { None, LoginRequired, ExpiredLogin, MissingCli, RateLimited, Network, Timeout, Rejected, NoData }
internal enum UsageConnection { Waiting, Updating, Ready, LoginRequired, MissingCli, RateLimited, Offline, Unavailable, Stale }

internal sealed record UsageProviderStatus(UsageConnection Connection, string Label, string Detail, bool HasCurrentData,
    DateTime? NextAttempt, bool Refreshing)
{
    public static UsageProviderStatus Create(RateLimitSnapshot? snapshot, UsageIssue issue, string? problem,
        bool refreshing, DateTime now, TimeSpan maximumAge, DateTime? retryAt = null)
    {
        bool current = snapshot?.Session?.Resets > now || snapshot?.Week?.Resets > now;
        var state = refreshing ? UsageConnection.Updating : issue switch
        {
            UsageIssue.LoginRequired or UsageIssue.ExpiredLogin => UsageConnection.LoginRequired,
            UsageIssue.MissingCli => UsageConnection.MissingCli,
            UsageIssue.RateLimited => UsageConnection.RateLimited,
            UsageIssue.Network or UsageIssue.Timeout => UsageConnection.Offline,
            UsageIssue.Rejected or UsageIssue.NoData => UsageConnection.Unavailable,
            _ => !current ? UsageConnection.Waiting : now - snapshot!.Updated > maximumAge ? UsageConnection.Stale : UsageConnection.Ready
        };
        string label = state switch
        {
            UsageConnection.Updating => "Güncelleniyor…", UsageConnection.Ready => "Bağlı · kullanım güncel",
            UsageConnection.LoginRequired => "Oturum gerekli", UsageConnection.MissingCli => "CLI bulunamadı",
            UsageConnection.RateLimited => "Sorgu beklemede", UsageConnection.Offline => "Bağlantı kurulamadı",
            UsageConnection.Unavailable => "Kullanım alınamadı", UsageConnection.Stale => "Son bilinen veri",
            _ => "Veri bekleniyor"
        };
        string detail = state switch
        {
            UsageConnection.Ready => "Yüzdeler kullanılan kotayı gösterir.",
            UsageConnection.Updating => "Kullanım arka planda sorgulanıyor.",
            UsageConnection.Stale => "Veri bir süredir doğrulanamadı; otomatik güncelleme bekleniyor.",
            UsageConnection.Waiting => "Henüz güncel limit bilgisi alınamadı.",
            _ => problem ?? "CLI oturumunu ve internet bağlantısını kontrol et."
        };
        detail = L.T(detail);
        if (current && state is not UsageConnection.Ready) detail = L.T("Son bilinen değerler gösteriliyor. ") + detail;
        return new(state, L.T(label), detail, current, retryAt > now ? retryAt : null, refreshing);
    }

    public string BarText(string name, RateLimitSnapshot? snapshot, DateTime now, bool compact)
    {
        var values = new List<string>();
        if (snapshot?.Session is { } session && session.Resets > now) values.Add(L.F($"%{session.Percent:0}"));
        if (snapshot?.Week is { } week && week.Resets > now && (!compact || values.Count == 0)) values.Add(L.F($"hafta %{week.Percent:0}"));
        string state = Connection switch
        {
            UsageConnection.Ready => "", UsageConnection.Updating => compact ? "↻" : "yenileniyor",
            UsageConnection.LoginRequired => "giriş yap", UsageConnection.MissingCli => "CLI yok",
            UsageConnection.RateLimited => "bekle", UsageConnection.Offline => "bağlantı yok",
            UsageConnection.Stale => "eski veri", UsageConnection.Unavailable => "veri yok", _ => "bekleniyor"
        };
        return name + (values.Count == 0 ? "" : " " + string.Join(" · ", values)) + (state.Length == 0 ? "" : " · " + L.T(state));
    }
}

using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Claude kullanımını ve sağlayıcıların hesap limitlerini arka planda yeniler.
/// </summary>
public static class UsageService
{
    private static readonly ClaudeUsage Reader = new();

    private static WidgetManager? _manager;
    private static int _reading;

    public static UsageSnapshot Snapshot { get; private set; } = UsageSnapshot.Empty;

    /// <summary>Claude'un kendi limit yüzdeleri (durum satırı betiği yazdıysa); yoksa null.</summary>
    public static RateLimitSnapshot? Limits { get; private set; }
    public static RateLimitSnapshot? ClaudeAccountLimits { get; private set; }
    public static RateLimitSnapshot? CodexLimits { get; private set; }
    public static bool CodexRefreshFailed { get; private set; }
    public static bool Refreshing => Volatile.Read(ref _reading) != 0 || _nextCodexRefresh == DateTime.MaxValue;
    private static bool _accountReading;
    internal static UsageProviderStatus ProviderStatus(bool codex, DateTime? at = null) => UsageProviderStatus.Create(
        codex ? CodexLimits : ClaudeAccountLimits, codex ? CodexUsage.Issue : AccountUsage.Issue,
        codex ? CodexUsage.Problem : AccountUsage.Problem,
        codex ? _nextCodexRefresh == DateTime.MaxValue : _accountReading,
        at ?? DateTime.Now, TimeSpan.FromMinutes(codex ? 5 : 7), codex
            ? CodexUsage.Issue == UsageIssue.RateLimited && _nextCodexRefresh != DateTime.MaxValue ? _nextCodexRefresh.ToLocalTime() : null
            : AccountUsage.NextAttempt);

    internal static void RefreshAccount(bool codex)
    {
        if (codex)
        {
            if (_nextCodexRefresh != DateTime.MaxValue) _nextCodexRefresh = DateTime.MinValue;
            RefreshCodex();
        }
        else
        {
            if (Volatile.Read(ref _reading) == 0) _accountAt = DateTime.MinValue;
            Refresh();
        }
    }

    public static void RefreshAccounts()
    {
        if (Volatile.Read(ref _reading) == 0) _accountAt = DateTime.MinValue;
        if (_nextCodexRefresh != DateTime.MaxValue) _nextCodexRefresh = DateTime.MinValue;
        Refresh();
        RefreshCodex();
    }

    /// <summary>İlk okuma bitince ve her yenilemede (arayüz iş parçacığında).</summary>
    public static event Action? Changed;

    public static bool Available => Reader.Available;

    public static long SessionLimit => _manager?.Settings.UsageSessionLimit ?? 0;
    public static long WeekLimit => _manager?.Settings.UsageWeekLimit ?? 0;

    public static void Configure(WidgetManager manager)
    {
        _manager = manager;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        bool claude=false, codex=false;
        void Sync(bool periodic)
        {
            var settings=manager.Settings;
            bool showClaude=settings.TopBar && !settings.HiddenBarItems.Contains("claude");
            bool showCodex=settings.TopBar && !settings.HiddenBarItems.Contains("codex");
            timer.IsEnabled=showClaude || showCodex;
            bool readClaude=showClaude && (periodic || !claude);
            bool readCodex=showCodex && (periodic || !codex);
            claude=showClaude;
            codex=showCodex;
            if (readClaude) Refresh();
            if (readCodex) RefreshCodex();
        }
        timer.Tick += (_,_)=>Sync(true);
        manager.Changed += ()=>Sync(false);
        Sync(false);
    }

    /// <summary>Elle girilen gerçek yüzde. resets: yerel saatte sıfırlanma anı.</summary>
    public static void SetManual(bool week, double percent, DateTime resets)
    {
        if (_manager is null) return;
        if (week) (_manager.Settings.ManualWeekPercent, _manager.Settings.ManualWeekResets) = (percent, resets);
        else (_manager.Settings.ManualSessionPercent, _manager.Settings.ManualSessionResets) = (percent, resets);
        _manager.Save();
        Refresh();
    }

    /// <summary>"21 19:40" ya da "20 20:00 +3" (yüzde, saat, isteğe bağlı kaç gün sonra) → (yüzde, sıfırlanma anı).</summary>
    public static (double Percent, DateTime Resets)? ParseManual(string text, DateTime now)
    {
        var parts = text.Replace("%", "").Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 2 or > 3) return null;
        if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var percent) || percent is < 0 or > 100) return null;
        if (!TimeSpan.TryParse(parts[1].Replace('.', ':'), CultureInfo.InvariantCulture, out var time) || time.TotalHours >= 24) return null;
        int days = 0;
        if (parts.Length == 3 && !int.TryParse(parts[2].TrimStart('+'), out days)) return null;
        var resets = now.Date + time + TimeSpan.FromDays(days);
        if (parts.Length == 2 && resets <= now) resets = resets.AddDays(1);
        return (percent, resets);
    }

    public static void SetLimits(long session, long week)
    {
        if (_manager is null) return;
        _manager.Settings.UsageSessionLimit = Math.Max(0, session);
        _manager.Settings.UsageWeekLimit = Math.Max(0, week);
        _manager.Save();
        Changed?.Invoke();
    }

    private static DateTime _accountAt;
    private static RateLimitSnapshot? _account;
    private static DateTime _nextCodexRefresh;

    private static async void RefreshCodex()
    {
        if (DateTime.UtcNow < _nextCodexRefresh) return;
        _nextCodexRefresh = DateTime.MaxValue;
        Changed?.Invoke();
        try
        {
            var limits = await Task.Run(CodexUsage.FetchAsync);
            CodexRefreshFailed = limits is null;
            if (limits is not null) CodexLimits = limits;
        }
        finally
        {
            _nextCodexRefresh = DateTime.UtcNow.AddMinutes(2);
        }
        Changed?.Invoke();
    }

    /// <summary>Hesaptan (dakikada bir) ya da durum satırı dosyasından gelen en yeni gerçek limitler.</summary>
    private static async Task<RateLimitSnapshot?> CurrentLimitsAsync()
    {
        // Sunucu sık sorguyu 429 ile reddediyor: dakikada bir değil, 3 dakikada bir sor; ilk değer önbellekten gelir.
        _account ??= AccountUsage.ReadCache();
        if (DateTime.Now - _accountAt > TimeSpan.FromMinutes(3))
        {
            _accountAt = DateTime.Now;
            _accountReading = true;
            ClaudeAccountLimits ??= _account;
            Changed?.Invoke();
            try { _account = await AccountUsage.FetchAsync() ?? _account; }
            finally { _accountReading = false; }
        }
        var now = DateTime.Now;
        var account = _account is null ? null : new RateLimitSnapshot(_account.Session is { } s && s.Resets > now ? s : null, _account.Week is { } w && w.Resets > now ? w : null, _account.Updated);
        var file = RateLimits.Read();
        var automatic = file is not null && (account is null ||
            (account.Session is null && account.Week is null) || file.Updated > account.Updated) ? file : account;
        ClaudeAccountLimits = automatic;
        if (_manager?.Settings is not { } settings) return automatic;
        var session = automatic?.Session ?? (settings.ManualSessionResets > now ? new LimitWindow(settings.ManualSessionPercent, settings.ManualSessionResets) : null);
        var week = automatic?.Week ?? (settings.ManualWeekResets > now ? new LimitWindow(settings.ManualWeekPercent, settings.ManualWeekResets) : null);
        return session is null && week is null ? null : new RateLimitSnapshot(session, week, automatic?.Updated ?? now);
    }

    public static async void Refresh()
    {
        // Üst üste binen okumalar olmasın (ilk okuma birkaç saniye sürebilir).
        if (Interlocked.Exchange(ref _reading, 1) == 1) return;
        try
        {
            Limits = await CurrentLimitsAsync();
            Snapshot = await Task.Run(() => Reader.Read());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Error("Claude kullanımı okunamadı", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _reading, 0);
            Changed?.Invoke();
        }
    }

    /// <summary>"5M", "800K", "5.000.000", "1,5M" → token sayısı; çözülemezse null.</summary>
    public static long? ParseAmount(string text)
    {
        text = text.Trim().Replace(" ", "");
        if (text.Length == 0) return null;
        double factor = 1;
        char last = char.ToUpperInvariant(text[^1]);
        if (last is 'K' or 'M' or 'B')
        {
            factor = last == 'K' ? 1e3 : last == 'M' ? 1e6 : 1e9;
            text = text[..^1];
        }
        // "5.000.000" (nokta binlik) ile "1,5" (virgül ondalık) ayrımı: birden çok nokta ya da nokta+3 hane binliktir.
        text = text.Count(c => c == '.') > 1 || (text.Contains('.') && text.Length - text.IndexOf('.') == 4 && factor == 1) ? text.Replace(".", "") : text.Replace(',', '.');
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value >= 0 ? (long)Math.Round(value * factor) : null;
    }
}

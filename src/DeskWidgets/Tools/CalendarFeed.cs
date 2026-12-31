using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Bağlanan ICS takvimlerini 15 dakikada bir indirir, olayları çözer ve yaklaşan olay için bildirim verir.
/// Adres gizli bilgidir (Google/Outlook "gizli adres" tek başına erişim sağlar): yalnızca ayarlarda tutulur,
/// günlüğe yazılmaz, hata iletilerine konmaz, yalnızca takvim sağlayıcısına gönderilir.
/// </summary>
public static class CalendarFeed
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static WidgetManager? _manager;
    /// <summary>Adres → indirilen ya da önbellekten okunan takvim metni.</summary>
    private static readonly Dictionary<string, string> Raw = new();
    private static readonly HashSet<string> Notified = new();
    private static bool _loading, _again;

    public static IReadOnlyList<CalendarEvent> Events { get; private set; } = Array.Empty<CalendarEvent>();
    public static DateTime? Updated { get; private set; }
    /// <summary>Son indirmenin kısa açıklaması (adres içermez); sorun yoksa null.</summary>
    public static string? Problem { get; private set; }
    public static event Action? Changed;

    public static bool Connected => _manager?.Settings.CalendarUrls.Count > 0;

    /// <summary>Google'ın herkese açık Türkiye resmi tatil takvimi (gizli değildir).</summary>
    public const string HolidayUrl = "https://calendar.google.com/calendar/ical/tr.turkish%23holiday%40group.v.calendar.google.com/public/basic.ics";
    public static bool HolidaysShown => _manager?.Settings.CalendarUrls.Contains(HolidayUrl) == true;

    /// <summary>Bağlı takvimler; ad takvimin kendisinden, yoksa sağlayıcının alan adından gelir.</summary>
    public static IReadOnlyList<(string Url, string Name)> Calendars =>
        (_manager?.Settings.CalendarUrls ?? new()).Select(url => (url, NameOf(url))).ToList();

    private static string NameOf(string url) =>
        (Raw.TryGetValue(url, out var text) ? IcsCalendar.CalendarName(text) : null)
        ?? (Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "takvim");

    private static string LegacyCache => Path.Combine(SettingsStore.Folder, "calendar.ics");

    // Dosya adında adresin kendisi görünmez.
    private static string CachePath(string url) => Path.Combine(SettingsStore.Folder,
        "calendar-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..12] + ".ics");

    public static void Configure(WidgetManager manager)
    {
        _manager = manager;
        var urls = manager.Settings.CalendarUrls;
        // Tek adresli eski ayar listeye taşınır.
        if (!string.IsNullOrWhiteSpace(manager.Settings.CalendarUrl))
        {
            var old = manager.Settings.CalendarUrl;
            if (!urls.Contains(old)) urls.Add(old);
            manager.Settings.CalendarUrl = "";
            manager.Save();
            try { if (File.Exists(LegacyCache) && !File.Exists(CachePath(old))) File.Move(LegacyCache, CachePath(old)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        foreach (var url in urls)
        {
            try { if (File.Exists(CachePath(url))) Raw[url] = File.ReadAllText(CachePath(url)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Reparse();
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        refresh.Tick += (_, _) => _ = RefreshAsync();
        refresh.Start();
        var alerts = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        alerts.Tick += (_, _) => CheckAlerts();
        alerts.Start();
        _ = RefreshAsync();
    }

    /// <summary>Takvim ekler (boş = hepsini kaldır). Eklenemezse neden olduğunu döndürür, eklendiyse null.</summary>
    public static string? Connect(string? input)
    {
        if (_manager is null) return "Uygulama hazır değil.";
        input = (input ?? "").Trim();
        if (input.Length == 0)
        {
            foreach (var old in _manager.Settings.CalendarUrls.ToList()) Remove(old);
            return null;
        }
        var url = Normalize(input);
        if (url is null) return "Adres https:// ya da webcal:// ile başlamalı.";
        if (_manager.Settings.CalendarUrls.Contains(url)) return "Bu takvim zaten bağlı.";
        _manager.Settings.CalendarUrls.Add(url);
        _manager.Save();
        _ = RefreshAsync();
        return null;
    }

    /// <summary>Bir takvimin bağlantısını ve indirilen kopyasını siler.</summary>
    public static void Remove(string url)
    {
        if (_manager is null || !_manager.Settings.CalendarUrls.Remove(url)) return;
        _manager.Save();
        Raw.Remove(url);
        try { File.Delete(CachePath(url)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (!Connected) Updated = null;
        Problem = null;
        Reparse();
        Changed?.Invoke();
        _ = RefreshAsync(); // Kalanların durumu güncellensin.
    }

    public static string? Normalize(string input)
    {
        input = input.Trim();
        if (input.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) input = "https://" + input[9..];
        return Uri.TryCreate(input, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : null;
    }

    public static async Task RefreshAsync()
    {
        if (_manager is null || !Connected) return;
        // İndirme sürerken takvim eklenirse bitince bir tur daha atılır.
        if (_loading) { _again = true; return; }
        _loading = true;
        try
        {
            do
            {
                _again = false;
                string? problem = null;
                foreach (var url in _manager.Settings.CalendarUrls.ToList())
                {
                    var (text, error) = await DownloadAsync(url);
                    if (!_manager.Settings.CalendarUrls.Contains(url)) continue; // Bu arada kaldırıldı.
                    if (text is null)
                    {
                        problem ??= _manager.Settings.CalendarUrls.Count > 1 ? $"{NameOf(url)}: {error}" : error;
                        continue;
                    }
                    Raw[url] = text;
                    Updated = DateTime.Now;
                    try { Directory.CreateDirectory(SettingsStore.Folder); File.WriteAllText(CachePath(url), text); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                Problem = problem;
                Reparse();
                Changed?.Invoke();
            }
            while (_again);
        }
        finally
        {
            _loading = false;
        }
    }

    private static async Task<(string? Text, string? Error)> DownloadAsync(string url)
    {
        try
        {
            string text = await Http.GetStringAsync(url);
            return text.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase)
                ? (text, null)
                : (null, "Adres bir takvim dosyası döndürmedi. Gizli ICS adresini kontrol et.");
        }
        catch (HttpRequestException ex)
        {
            // Adres hata iletisinde de çıkabilir; yalnızca durum kodunu göster.
            Logger.Error("Takvim indirilemedi: " + (ex.StatusCode?.ToString() ?? ex.GetType().Name));
            return (null, ex.StatusCode is { } code ? $"Takvim indirilemedi ({(int)code}). Adres geçersiz ya da iptal edilmiş olabilir." : "Takvim indirilemedi (bağlantı?).");
        }
        catch (TaskCanceledException)
        {
            return (null, "Takvim indirilemedi (zaman aşımı).");
        }
        catch (InvalidOperationException ex)
        {
            Logger.Error("Takvim indirilemedi: " + ex.GetType().Name);
            return (null, "Takvim indirilemedi.");
        }
    }

    private static void Reparse() =>
        Events = Merge((_manager?.Settings.CalendarUrls ?? new()).Where(Raw.ContainsKey).Select(url => Raw[url]),
            DateTime.Today.AddDays(-31), DateTime.Today.AddDays(150));

    /// <summary>Birden çok takvimi tek listede birleştirir; iki takvimde birden duran olay bir kez görünür.</summary>
    public static List<CalendarEvent> Merge(IEnumerable<string> calendars, DateTime from, DateTime to)
    {
        var events = new List<CalendarEvent>();
        foreach (var text in calendars)
        {
            try { events.AddRange(IcsCalendar.Parse(text, from, to)); }
            catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException)
            {
                Problem = "Takvim dosyası okunamadı.";
                Logger.Error("Takvim ayrıştırılamadı: " + ex.GetType().Name);
            }
        }
        return events.Distinct().OrderBy(e => e.Start).ThenBy(e => e.Title).ToList();
    }

    public static IEnumerable<CalendarEvent> On(DateTime day)
    {
        var d = day.Date;
        var next = d.AddDays(1);
        return Events.Where(e => e.Start < next && (e.End > d || e.Start.Date == d)).OrderByDescending(e => e.AllDay).ThenBy(e => e.Start);
    }

    /// <summary>Şimdi sürmekte olan ya da yaklaşan, tüm gün olmayan ilk olay (<paramref name="within"/> içinde başlayan).</summary>
    public static CalendarEvent? Next(DateTime now, TimeSpan within) =>
        Events.Where(e => !e.AllDay && e.End > now && e.Start <= now + within).OrderBy(e => e.Start).FirstOrDefault();

    private static void CheckAlerts()
    {
        if (_manager is not { Settings.CalendarAlerts: true } || !Connected) return;
        var now = DateTime.Now;
        foreach (var e in Events.Where(e => !e.AllDay && e.Start > now && e.Start <= now.AddMinutes(10)))
        {
            if (!Notified.Add(e.Title + "|" + e.Start.Ticks)) continue;
            int minutes = Math.Max(1, (int)Math.Ceiling((e.Start - now).TotalMinutes));
            ToastWindow.Show(L.F($"{minutes} dk sonra"), e.JoinUrl is null ? e.Title : e.Title + L.T("  ·  takvimde \"Katıl\" düğmesi var"));
        }
    }
}

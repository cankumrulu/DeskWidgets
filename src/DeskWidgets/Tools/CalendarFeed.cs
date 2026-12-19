using System.Net.Http;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Bağlanan ICS takvimini 15 dakikada bir indirir, olayları çözer ve yaklaşan olay için bildirim verir.
/// Adres gizli bilgidir (Google/Outlook "gizli adres" tek başına erişim sağlar): yalnızca ayarlarda tutulur,
/// günlüğe yazılmaz, hata iletilerine konmaz, yalnızca takvim sağlayıcısına gönderilir.
/// </summary>
public static class CalendarFeed
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static WidgetManager? _manager;
    private static string _raw = "";
    private static readonly HashSet<string> Notified = new();
    private static int _loading;

    public static IReadOnlyList<CalendarEvent> Events { get; private set; } = Array.Empty<CalendarEvent>();
    public static DateTime? Updated { get; private set; }
    /// <summary>Son indirmenin kısa açıklaması (adres içermez); sorun yoksa null.</summary>
    public static string? Problem { get; private set; }
    public static event Action? Changed;

    public static bool Connected => !string.IsNullOrWhiteSpace(_manager?.Settings.CalendarUrl);
    private static string CachePath => Path.Combine(SettingsStore.Folder, "calendar.ics");

    public static void Configure(WidgetManager manager)
    {
        _manager = manager;
        try { if (File.Exists(CachePath)) { _raw = File.ReadAllText(CachePath); Reparse(); } }
        catch (IOException) { }
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        refresh.Tick += (_, _) => _ = RefreshAsync();
        refresh.Start();
        var alerts = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        alerts.Tick += (_, _) => CheckAlerts();
        alerts.Start();
        _ = RefreshAsync();
    }

    /// <summary>Adresi kaydeder (boş = bağlantıyı kaldır). Geçersizse neden olduğunu döndürür, geçerliyse null.</summary>
    public static string? Connect(string? input)
    {
        if (_manager is null) return "Uygulama hazır değil.";
        input = (input ?? "").Trim();
        if (input.Length == 0)
        {
            _manager.Settings.CalendarUrl = "";
            _manager.Save();
            _raw = "";
            Events = Array.Empty<CalendarEvent>();
            Updated = null;
            Problem = null;
            try { File.Delete(CachePath); } catch (IOException) { }
            Changed?.Invoke();
            return null;
        }
        var url = Normalize(input);
        if (url is null) return "Adres https:// ya da webcal:// ile başlamalı.";
        _manager.Settings.CalendarUrl = url;
        _manager.Save();
        _ = RefreshAsync();
        return null;
    }

    public static string? Normalize(string input)
    {
        input = input.Trim();
        if (input.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) input = "https://" + input[9..];
        return Uri.TryCreate(input, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.ToString() : null;
    }

    public static async Task RefreshAsync()
    {
        if (_manager is null || !Connected) return;
        if (Interlocked.Exchange(ref _loading, 1) == 1) return;
        try
        {
            string text = await Http.GetStringAsync(_manager.Settings.CalendarUrl);
            if (!text.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
            {
                Problem = "Adres bir takvim dosyası döndürmedi. Gizli ICS adresini kontrol et.";
            }
            else
            {
                _raw = text;
                Updated = DateTime.Now;
                Problem = null;
                try { Directory.CreateDirectory(SettingsStore.Folder); File.WriteAllText(CachePath, text); }
                catch (IOException) { }
                Reparse();
            }
        }
        catch (HttpRequestException ex)
        {
            // Adres hata iletisinde de çıkabilir; yalnızca durum kodunu göster.
            Problem = ex.StatusCode is { } code ? $"Takvim indirilemedi ({(int)code}). Adres geçersiz ya da iptal edilmiş olabilir." : "Takvim indirilemedi (bağlantı?).";
            Logger.Error("Takvim indirilemedi: " + (ex.StatusCode?.ToString() ?? ex.GetType().Name));
        }
        catch (TaskCanceledException)
        {
            Problem = "Takvim indirilemedi (zaman aşımı).";
        }
        finally
        {
            Interlocked.Exchange(ref _loading, 0);
        }
        Changed?.Invoke();
    }

    private static void Reparse()
    {
        try
        {
            Events = IcsCalendar.Parse(_raw, DateTime.Today.AddDays(-31), DateTime.Today.AddDays(150));
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException)
        {
            Problem = "Takvim dosyası okunamadı.";
            Logger.Error("Takvim ayrıştırılamadı: " + ex.GetType().Name);
        }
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
            ToastWindow.Show($"{minutes} dk sonra", e.JoinUrl is null ? e.Title : e.Title + "  ·  takvimde \"Katıl\" düğmesi var");
        }
    }
}

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DeskWidgets.Core;
using DeskWidgets.Tools;
using L = DeskWidgets.Core.Localization;

internal static class LocalizationTests
{
    internal static void Run(Action<string, bool, string> verify)
    {
        var previous = L.Language;
        var oldUi = CultureInfo.CurrentUICulture;
        var oldDefault = CultureInfo.DefaultThreadCurrentUICulture;
        var numbers = CultureInfo.CurrentCulture;
        string folder = Path.Combine(Path.GetTempPath(), "dw-language-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            verify("Dil: eski ayarlarda Türkçe varsayılan kalır", JsonSerializer.Deserialize<AppSettings>("{}")!.Language == "tr", "");
            verify("Dil: desteklenmeyen/null tercihler güvenli Türkçeye döner", L.Normalize(null) == "tr" && L.Normalize("fr") == "tr" && L.Normalize(" EN-US ") == "en", "");
            L.Use("en");
            verify("Dil: İngilizce katalog ve bilinmeyen metin geri dönüşü", L.T("Genel") == "General" && L.T("Kişisel notum") == "Kişisel notum", "");
            verify("Dil: önceden yüklenmiş widget, renk ve tur tanımları eski dilde kalmaz", WidgetRegistry.Find("note")!.DisplayName == "Note" && ThemeService.Accents[0].Name == "Green" && OnboardingStep.All[0].Title == "Welcome to DeskWidgets", "");
            verify("Dil: tarih kültürü değişir, sayı/komut ayrıştırma kültürü değişmez", L.Culture.Name == "en-US" && CultureInfo.CurrentUICulture.Name == "en-US" && Equals(numbers, CultureInfo.CurrentCulture), "");
            string user = "İş notları {0} C:\\Özel\\Dosya.txt";
            verify("Dil: biçimlendirme kullanıcı metnine ve dosya yoluna dokunmaz", L.F($"Kaydedildi: {user}") == "Saved: " + user, "");
            verify("Dil: kalan süre, yüzde ve ekran süresi İngilizce", UsageDetailsView.Countdown(DateTime.Today.AddHours(3), DateTime.Today) == "3 h 0 min remaining" && L.F($"hafta %{12:0}") == "week 12%" && ScreenTime.Format(3660) == "1h 1m", "");
            string? catalogError = null;
            foreach (var (key, value) in L.Catalog)
            {
                try
                {
                    CompositeFormat.Parse(key); CompositeFormat.Parse(value);
                    string Slots(string text) => string.Join(",", Regex.Matches(text, @"(?<!\{)\{(\d+)(?:[:,}])").Select(m => int.Parse(m.Groups[1].Value)).Order());
                    if (string.IsNullOrWhiteSpace(value) || Slots(key) != Slots(value)) { catalogError = key; break; }
                }
                catch (FormatException) { catalogError = key; break; }
            }
            verify("Dil: katalogdaki tüm çevirilerin biçim alanları geçerli ve eksiksiz", catalogError is null && L.Catalog.Count >= 1000, catalogError ?? "");
            var settings = new AppSettings { Language = "en", FirstRunDone = true, AutoSettingsBackup = false };
            settings.Widgets.Add(new WidgetConfig { Type = "note", Settings = new() { ["text"] = user } });
            SettingsStore.SaveTo(settings, folder);
            var loaded = SettingsStore.LoadFrom(folder);
            verify("Dil: tercih kaydedilir ve kişisel içerik değişmez", loaded.Language == "en" && loaded.Widgets.Single().Settings["text"] == user, "");
            var document = SettingsBackup.Create(settings, new BackupSelection());
            verify("Dil: görünüm yedeği dil tercihini taşır", SettingsBackup.Merge(new AppSettings(), document, new BackupSelection()).Language == "en", "");
            document.Values.Remove("Language");
            verify("Dil: eski yedek mevcut dil tercihini sıfırlamaz", SettingsBackup.Merge(settings, document, new BackupSelection()).Language == "en", "");
            var now = new DateTime(2026, 12, 25, 12, 0, 0);
            verify("Dil: mevcut Türkçe hatırlatıcı sözdizimi korunur", CommandEngine.ParseDated("yarın 09:00 İş notu", now) is { } reminder && reminder.When == now.Date.AddDays(1).AddHours(9) && reminder.Message == "İş notu", "");
            verify("Dil: İngilizce günler ve süre birimleri desteklenir", CommandEngine.ParseDated("tomorrow 09:00 Work notes", now)?.When == now.Date.AddDays(1).AddHours(9) && CommandEngine.ParseReminder("2h Work notes", now)?.When == now.AddHours(2), "");
            verify("Dil: hava durumu ile düğme durumları ayrı çevrilir", L.T("Açık") == "On" && L.T("Açık", "Weather") == "Clear" && L.T("Kapalı", "Weather") == "Overcast", "");
            L.Use("tr");
            verify("Dil: Türkçeye dönüş ve özgün metinler", L.T("Genel") == "Genel" && ScreenTime.Format(3660) == "1s 1d", "");
        }
        finally
        {
            L.Use(previous); CultureInfo.CurrentUICulture = oldUi; CultureInfo.DefaultThreadCurrentUICulture = oldDefault;
            Directory.Delete(folder, true);
        }
    }
}

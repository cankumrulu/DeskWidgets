using DeskWidgets.Core;

/// <summary>Başlat araması ve kategorileri: yalnızca örnek uygulamalar, geçici kayıt dosyası.</summary>
internal static class StartSearchTests
{
    internal static void Run(Action<string, bool, string> verify)
    {
        var folder = Path.Combine(Path.GetTempPath(), "DeskWidgets-search-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(folder, "launches.json");
        AppLearning.UseFile(file);
        var now = new DateTime(2026, 3, 1, 12, 0, 0);
        InstalledApp App(string name, string id = "") => new(name, id.Length > 0 ? id : name, "");
        var apps = new[] { App("Wallet"), App("WampServer"), App("Wa"), App("İleti", "one"), App("İleti", "two") };
        string Rank(string text, bool learn = true) => string.Join(",", CommandEngine.RankApps(apps, text, learn, now).Select(a => a.Id));

        var before = Rank("wa");
        AppLearning.Record("WampServer", now.AddHours(-2));
        AppLearning.Record("WampServer", now.AddHours(-1));
        verify("Başlat araması: tam ad her zaman önde, sık açılan benzerlerinin önüne geçer",
            before.StartsWith("Wa,") && Rank("wa") == "Wa,WampServer,Wallet", $"{before} / {Rank("wa")}");
        verify("Başlat araması: öğrenme kapalıyken sıra değişmez", Rank("wa", false) == before, Rank("wa", false));

        AppLearning.Record("two", now);
        verify("Başlat araması: Türkçe İ ve aynı adlı uygulamalar ayrı sayılır",
            Rank("il").StartsWith("two,one") && Rank("İL").StartsWith("two,one"), Rank("il"));

        AppLearning.UseFile(file);
        var saved = File.ReadAllText(file);
        verify("Başlat araması: kayıt yeniden okunur ve aranan metni içermez",
            AppLearning.Score("WampServer", now) > 1.9 && !saved.Contains("\"wa\"", StringComparison.OrdinalIgnoreCase), saved);
        verify("Başlat araması: eski açılışların ağırlığı azalır",
            AppLearning.Score("WampServer", now.AddDays(28)) < .6, "");

        for (int i = 0; i < AppLearning.Limit + 20; i++) AppLearning.Record("app" + i, now.AddSeconds(i));
        var lines = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)).RootElement.EnumerateObject().Count();
        verify("Başlat araması: kayıt sınırlı kalır", lines == AppLearning.Limit, lines.ToString());
        AppLearning.Clear();
        verify("Başlat araması: sıfırlanabilir", AppLearning.Score("two", now) == 0, "");
        Directory.Delete(folder, true);

        var samples = new[] { App("Spotify"), App("Büyüteç"), App("Visual Studio Code"), App("Steam"), App("WhatsApp"), App("Bilinmeyen Şey"), App("İnternet Tarayıcı Chrome") };
        var groups = AppCategories.Group(samples);
        string Of(string name) => AppCategories.Of(App(name));
        verify("Başlat kategorileri: her uygulama tam bir kez yer alır, eşleşmeyen kaybolmaz",
            groups.Sum(g => g.Apps.Count) == samples.Length && groups.Any(g => g.Name == AppCategories.Other), "");
        verify("Başlat kategorileri: bilinen adlar doğru yere düşer",
            Of("Spotify") == "Eğlence" && Of("Büyüteç") == "Erişilebilirlik" && Of("Visual Studio Code") == "Geliştirme"
            && Of("Steam") == "Oyunlar" && Of("WhatsApp") == "İletişim" && Of("Google Chrome") == "İnternet",
            string.Join(",", samples.Select(a => AppCategories.Of(a))));

        var pins = new List<DockItem> { new("Grup", "group:1") { Renamed = true, Glyph = "x", Children = new() { new("a", "a") } } };
        var json = System.Text.Json.JsonSerializer.Serialize(pins);
        var old = System.Text.Json.JsonSerializer.Deserialize<StartLook>("{\"Size\":2}")!;
        verify("Başlat ayarları: eski dosya yeni alanlarda varsayılana düşer, grup simgesi saklanır",
            old.Columns == 0 && old.AllView == 0 && old.AgendaSummary && json.Contains("\"Glyph\":\"x\""), json);
    }
}

using System.Text.Json;
using DeskWidgets.Core;

internal static class CommandLibraryTests
{
    public static void Run(Action<string, bool, string> verify)
    {
        string root = Path.Combine(Path.GetTempPath(), "dw-command-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>("{}")!; int saves = 0;
            var launched = new List<CommandLink>();
            var library = new CommandLibrary(settings, () => saves++, link => { if (link.Name == "Fail") throw new IOException(); launched.Add(link); });
            verify("Komutlar: eski ayarlar boş listelerle açılır", settings.CommandKeepRecents && settings.CommandRecents.Count == 0 && settings.CommandFavorites.Count == 0 && settings.PersonalCommands.Count == 0, "");
            var target = new CommandReference("target", "Example.App!Main", "Example");
            library.ToggleFavorite(target); library.ToggleFavorite(target with { Value = "example.app!main" });
            verify("Komutlar: favori kimliği büyük/küçük harften etkilenmez", settings.CommandFavorites.Count == 0, "");
            for (int i = 0; i < 15; i++) library.Remember(new("target", $"Test{i}.App!Main", $"Test{i}"));
            verify("Komutlar: geçmiş en fazla 12 kayıt tutar", settings.CommandRecents.Count == 12 && settings.CommandRecents[0].Title == "Test14", "");
            library.Remember(settings.CommandRecents[5]);
            verify("Komutlar: tekrar kullanılan kayıt çoğalmaz ve başa gelir", settings.CommandRecents.Count == 12 && settings.CommandRecents[0].Title == "Test9", "");
            library.SetKeepRecents(false); library.Remember(target);
            verify("Komutlar: geçmiş kapalıyken yeni kayıt tutulmaz", settings.CommandRecents[0].Title == "Test9", "");
            library.ClearRecents(); library.SetKeepRecents(true);
            library.Remember(null);
            verify("Komutlar: kaydedilmeyen sonuçlar geçmişe yazılmaz", settings.CommandRecents.Count == 0, "");
            var alias = library.SavePersonal(null, "  MÜZİK  ", new[] { new CommandLink("Example", target.Value) });
            verify("Komutlar: takma ad normalize edilir ve kaydetmek hedefi açmaz", alias.Name == "MÜZİK" && CommandLibrary.Normalize(alias.Name) == "müzik" && launched.Count == 0, "");
            Reject("Komutlar: Türkçe harflerle yinelenen ad reddedilir", () => library.SavePersonal(null, "müzik", alias.Targets), verify);
            Reject("Komutlar: yerleşik komut adları ezilemez", () => library.SavePersonal(null, "not özel", alias.Targets), verify);
            Reject("Komutlar: boş hedef listesi reddedilir", () => library.SavePersonal(null, "boş", Array.Empty<CommandLink>()), verify);
            Reject("Komutlar: yinelenen hedef reddedilir", () => library.SavePersonal(null, "tekrar", alias.Targets.Concat(alias.Targets)), verify);
            Reject("Komutlar: komut satırı hedef olamaz", () => library.SavePersonal(null, "yanlış", new[] { new CommandLink("Bad", "cmd /c echo test") }), verify);
            Reject("Komutlar: web veya ağ adresi grup hedefi olamaz", () => library.SavePersonal(null, "web", new[] { new CommandLink("Bad", "https://example.com") }), verify);
            Reject("Komutlar: grup hedef sınırı korunur", () => library.SavePersonal(null, "çok", Enumerable.Range(0, 13).Select(i => new CommandLink("App", $"Test{i}!App"))), verify);
            var reference = new CommandReference("personal", alias.Id, alias.Name); library.ToggleFavorite(reference); library.Remember(reference);
            var updated = library.SavePersonal(alias.Id, "iş", alias.Targets);
            verify("Komutlar: düzenleme kimliği korur, favori ve geçmiş adı güncellenir", updated.Id == alias.Id && settings.CommandFavorites[0].Title == "iş" && settings.CommandRecents[0].Title == "iş", "");
            library.RemovePersonal(alias.Id);
            verify("Komutlar: silinen takma adın favori ve geçmiş bağlantıları da kalkar", settings.PersonalCommands.Count == 0 && settings.CommandFavorites.Count == 0 && settings.CommandRecents.Count == 0, "");
            string folder = Path.Combine(root, "Folder with spaces"); Directory.CreateDirectory(folder);
            var group = library.SavePersonal(null, "iş alanı", new[] { new CommandLink("Folder", folder), new CommandLink("App", "Example.App!Main"), new CommandLink("Fail", "Fail.App!Main") });
            var result = library.RunTargets(group.Targets);
            verify("Komutlar: toplu açma sıralı, boşluklu yolları korur ve hatadan sonra sürer", result.Opened == 2 && result.Failed.SequenceEqual(new[] { "Fail" }) && launched[0].Target == folder && launched[1].Target == "Example.App!Main", "");
            result = library.RunTargets(new[] { new CommandLink("Missing", Path.Combine(root, "missing.exe")) });
            verify("Komutlar: bulunmayan hedef başlatılmaz", result.Opened == 0 && result.Failed.Count == 1 && launched.Count == 2, "");
            for (int i = 0; i < CommandLibrary.FavoriteLimit; i++) library.ToggleFavorite(new("target", $"Fav{i}!App", $"Fav{i}"));
            Reject("Komutlar: favori sınırı korunur", () => library.ToggleFavorite(target), verify);
            var normal = SettingsBackup.Create(settings, new());
            verify("Komutlar: kişisel ad ve hedefler normal yedeğe girmez", !normal.Values.ContainsKey("PersonalCommands") && !normal.Values.ContainsKey("CommandFavorites") && !normal.Values.ContainsKey("CommandRecents"), "");
            var personal = SettingsBackup.Create(settings, new(Personal: true));
            var imported = SettingsBackup.Merge(new(), personal, new(Personal: true));
            verify("Komutlar: açık kişisel seçimle favoriler ve grup tanımları yedekten gelir", imported.PersonalCommands.Count == 1 && imported.CommandFavorites.Count == 12 && imported.CommandRecents.Count == 0, "");
            imported = SettingsBackup.Merge(new(), personal, new());
            verify("Komutlar: içe aktarımda kişisel seçim yoksa kayıtlar alınmaz", imported.PersonalCommands.Count == 0 && imported.CommandFavorites.Count == 0, "");
            personal.Values.Remove("CommandFavorites"); personal.Values.Remove("PersonalCommands");
            imported = SettingsBackup.Merge(settings, personal, new(Personal: true));
            verify("Komutlar: eski kişisel yedekler yeni komut kayıtlarını silmez", imported.PersonalCommands.Count == 1 && imported.CommandFavorites.Count == 12, "");
            library.Remember(target); library.SetKeepRecents(false);
            string store = Path.Combine(root, "store"); SettingsStore.SaveTo(settings, store);
            var reloaded = SettingsStore.LoadFrom(store);
            verify("Komutlar: yeniden açılış için favori, geçmiş, grup ve tercih diske kaydedilir", reloaded.CommandFavorites.Count == 12 && reloaded.PersonalCommands.Count == 1 && reloaded.CommandRecents.Count == 1 && !reloaded.CommandKeepRecents, "");
            library.ClearRecents(); library.SetKeepRecents(true);
            verify("Komutlar: geçmişi temizlemek favori veya grubu silmez", settings.CommandRecents.Count == 0 && settings.CommandFavorites.Count == 12 && settings.PersonalCommands.Count == 1, "");
            settings.CommandRecents.Clear(); settings.CommandFavorites.Clear(); settings.PersonalCommands.Clear();
            using var assistant = new AssistantService(new WidgetManager(settings));
            var warnings = new List<string>();
            var engine = new CommandEngine(new WidgetManager(settings), assistant, () => saves++, link => launched.Add(link), warnings.Add);
            var apps = new[] { new InstalledApp("Example", "Example.App!Main") };
            var command = engine.Query("Example", apps).First();
            int before = launched.Count; command.Run();
            verify("Komut motoru: uygulama çalıştırılınca geçmişe girer", launched.Count == before + 1 && settings.CommandRecents.Count == 1 && command.Reference?.Kind == "target", "");
            engine.Library.ToggleFavorite(command.Reference!);
            var home = engine.Query("", Array.Empty<InstalledApp>());
            verify("Komut motoru: boş kutuda favoriler çalıştırılabilir ve yinelenmez", !home[0].IsExample && home[0].Detail.StartsWith("Favori") && home.Count(item => item.Reference?.Value == "Example.App!Main") == 1, "");
            before = launched.Count; home[0].Run();
            verify("Komut motoru: favori kayıt boş aramayla açılır", launched.Count == before + 1, "");
            verify("Komut motoru: favori araması uygulama dizinine bağımlı değil", engine.Query("Example", Array.Empty<InstalledApp>()).First().Reference?.Value == "Example.App!Main", "");
            var personalCommand = engine.Library.SavePersonal(null, "çalışma", new[] { new CommandLink("Folder", folder), new CommandLink("Example", "Example.App!Main") });
            before = launched.Count; engine.Query("ÇALIŞMA", apps).First().Run();
            verify("Komut motoru: grup adı Türkçe harflerle bulunur ve iki hedef açılır", launched.Count == before + 2 && settings.CommandRecents[0].Kind == "personal", "");
            verify("Komut motoru: hesaplama ve not metinleri kalıcı referans taşımaz", engine.Query("250*18%", apps).First().Reference is null && engine.Query("not özel içerik", apps).First().Reference is null, "");
            verify("Komut motoru: güvenli yerleşik komutlar doğru kimlikle favorilenebilir", engine.Query("Paneli aç", apps).First().Reference is { Kind: "builtin", Value: "settings" }, "");
            var missing = new CommandReference("target", Path.Combine(root, "missing.exe"), "Missing"); engine.Library.ToggleFavorite(missing);
            int recents = settings.CommandRecents.Count; engine.Query("Missing", apps).First().Run();
            verify("Komut motoru: açılamayan hedef geçmişe eklenmez ve uyarı verir", settings.CommandRecents.Count == recents && warnings.Count == 1, "");
            verify("Komut motoru: arama yalnızca öneri üretir, yan etkisi yoktur", engine.Query("çalışma", apps).Count > 0 && launched.Count == before + 2, "");
            verify("Komutlar: kaydetme bildirimleri verilir", saves > 20, "");
        }
        finally { Directory.Delete(root, true); }
    }
    private static void Reject(string name, Action action, Action<string, bool, string> verify)
    { bool rejected = false; try { action(); } catch (InvalidDataException) { rejected = true; } verify(name, rejected, ""); }
}

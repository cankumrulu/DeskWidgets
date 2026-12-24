using System.Text.Json;
using DeskWidgets.Core;

internal static class SettingsBackupTests
{
    public static void CheckLocal()
    {
        // Gerçek ayarlar yalnızca okunur. Tur açma, kaydetme veya geri yükleme çağrısı yapılmaz.
        var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(SettingsStore.Folder, "settings.json")))!;
        string root = Path.Combine(Path.GetTempPath(), "dw-backup-local-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(root, "local.dwbackup.json");
            SettingsBackup.Write(path, SettingsBackup.Create(settings, new()));
            var merged = SettingsBackup.Merge(settings, SettingsBackup.Read(path), new());
            if (merged.Widgets.Count != settings.Widgets.Count || merged.CalendarUrls.Count != settings.CalendarUrls.Count || merged.Hotkeys.Count != settings.Hotkeys.Count)
                throw new Exception("Yerel ayar yedekleme eşleşmedi.");
            Console.WriteLine("PASS: Güncel gerçek yerel ayarlar yazılmadan dışa/içe aktarım doğrulandı.");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    public static void Run(Action<string, bool, string> verify)
    {
        string root = Path.Combine(Path.GetTempPath(), "dw-backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var current = new AppSettings { FirstRunDone = true, TourDone = true, HideTaskbar = true, TaskbarStateBeforeHide = 3,
                CalendarUrls = new() { "https://example.invalid/private-calendar" }, Shelf = new() { "private-file" },
                Reminders = new() { new(DateTime.Now.AddDays(1), "private-reminder") },
                Widgets = new() { new() { Id = "note1", Type = "note", Left = 20, Settings = new() { ["text"] = "private-note", ["unknown-secret"] = "private-unknown" } },
                    new() { Id = "clock1", Type = "clock", Settings = new() { ["showSeconds"] = "true" } } },
                DockItems = new() { new("Example", "example.exe") },
                Removed = new() { new() { Id = "todo1", Type = "todo", Settings = new() { ["items"] = "private-todo" } } } };
            var normal = SettingsBackup.Create(current, new());
            string json = JsonSerializer.Serialize(normal, SettingsBackup.Json);
            verify("Yedek: varsayılanda kişisel içerik ve gizli adresler dışarıda", !json.Contains("private-") && !json.Contains("CalendarUrls") && !json.Contains("Shelf"), "");
            verify("Yedek: güvenli widget tercihleri dahil", json.Contains("showSeconds") && json.Contains("DockItems"), "");
            current.Removed.Add(new WidgetConfig { Id = "legacy", Type = "usage" });
            verify("Yedek: eski sürümden kalan kaldırılmış widget kayıtları korunur", SettingsBackup.Merge(current, SettingsBackup.Create(current, new()), new()).Removed.Any(widget => widget.Type == "usage"), "");
            current.Removed.RemoveAt(current.Removed.Count - 1);
            string path = Path.Combine(root, "export.dwbackup.json");
            SettingsBackup.Write(path, normal);
            var read = SettingsBackup.Read(path);
            var merged = SettingsBackup.Merge(current, read, new());
            verify("İçe aktarım: hariç bırakılan not ve görev içerikleri korunur", merged.Widgets[0].Settings["text"] == "private-note" && merged.Removed[0].Settings["items"] == "private-todo", "");
            verify("İçe aktarım: çalışma durumu, tur ve görev çubuğu kurtarma bilgisi korunur", merged.FirstRunDone && merged.TourDone && merged.HideTaskbar && merged.TaskbarStateBeforeHide == 3, "");
            verify("İçe aktarım: seçilmeyen kişisel alanlar korunur", merged.CalendarUrls.SequenceEqual(current.CalendarUrls) && merged.Shelf.SequenceEqual(current.Shelf), "");
            verify("İçe aktarım: kaynak ayarlar yerinde değişmez", !ReferenceEquals(current.Widgets, merged.Widgets) && current.Widgets[0].Settings["text"] == "private-note", "");
            var personal = SettingsBackup.Create(current, new(Calendar: true, Personal: true));
            var clean = new AppSettings();
            merged = SettingsBackup.Merge(clean, personal, new(Calendar: true, Personal: true));
            verify("Yedek: açık seçimle kişisel içerikler ve takvim geri gelir", merged.Widgets[0].Settings["text"] == "private-note" && merged.CalendarUrls.Count == 1 && merged.Shelf.Count == 1 && merged.Reminders.Count == 1, "");
            merged = SettingsBackup.Merge(clean, personal, new());
            verify("İçe aktarım: dolu yedekte de kişisel içerik için ikinci seçim gerekir", merged.Widgets[0].Settings.Count == 0 && merged.CalendarUrls.Count == 0 && merged.Shelf.Count == 0, "");
            var source = new AppSettings { Accent = "#123456", Dock = false, Widgets = new() { new() { Id = "other", Type = "clock" } } };
            var sourceDoc = SettingsBackup.Create(source, new());
            merged = SettingsBackup.Merge(current, sourceDoc, new(Dock: false, Widgets: false, Appearance: true, Shortcuts: false));
            verify("İçe aktarım: yalnızca seçilen bölüm uygulanır", merged.Accent == "#123456" && merged.Dock && merged.Widgets[0].Id == "note1", "");
            merged = SettingsBackup.Merge(current, sourceDoc, new());
            verify("İçe aktarım: yeni yerleşimde bulunmayan widget silinmez", merged.Removed.Any(widget => widget.Id == "note1" && widget.Settings["text"] == "private-note"), "");
            var appearanceOnly = new BackupSelection(false, false, true, false);
            var appearance = SettingsBackup.Create(source, appearanceOnly);
            Reject("Yedek: boş seçim reddedilir", () => SettingsBackup.Create(current, new(false, false, false, false)), verify);
            Reject("Yedek: widget seçmeden kişisel içerik reddedilir", () => SettingsBackup.Create(current, new(Widgets: false, Personal: true)), verify);
            Reject("İçe aktarım: yedekte olmayan seçim reddedilir", () => SettingsBackup.Merge(current, appearance, new(true, false, false, false)), verify);
            Reject("Yedek: var olan dosyanın üzerine sessizce yazılmaz", () => SettingsBackup.Write(path, normal), verify);
            var bad = SettingsBackup.Create(current, new()); bad.Version = 99;
            Reject("Yedek: gelecek/bilinmeyen sürüm reddedilir", () => SettingsBackup.Merge(current, bad, new()), verify);
            bad = SettingsBackup.Create(current, new()); bad.Values["Wallpaper"] = JsonSerializer.SerializeToElement("unwanted");
            Reject("Yedek: desteklenmeyen ayar enjeksiyonu reddedilir", () => SettingsBackup.Merge(current, bad, new()), verify);
            bad = SettingsBackup.Create(current, new()); bad.Values["Widgets"] = JsonSerializer.SerializeToElement<object?>(null);
            Reject("Yedek: null widget listesi reddedilir", () => SettingsBackup.Merge(current, bad, new()), verify);
            bad = SettingsBackup.Create(current, new()); bad.Values["Scale"] = JsonSerializer.SerializeToElement(999);
            Reject("Yedek: geçersiz boyut reddedilir", () => SettingsBackup.Merge(current, bad, new()), verify);
            bad = SettingsBackup.Create(current, new()); bad.Values["Accent"] = JsonSerializer.SerializeToElement("broken");
            Reject("Yedek: bozuk renk reddedilir", () => SettingsBackup.Merge(current, bad, new()), verify);
            bad = SettingsBackup.Create(current, new()); bad.Values["Hotkeys"] = JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["command"] = "Ctrl+Alt+P" });
            Reject("Yedek: çakışan kısayollar reddedilir", () => SettingsBackup.Merge(current, bad, new()), verify);
            bad = SettingsBackup.Create(current, new()); bad.Values["Hotkeys"] = JsonSerializer.SerializeToElement(new Dictionary<string, string> { ["command"] = "Ctrl+C" });
            Reject("Yedek: günlük kullanımı engelleyen kısayol reddedilir", () => SettingsBackup.Merge(current, bad, new()), verify);
            bad = SettingsBackup.Create(current, new()); bad.Values["Widgets"] = JsonSerializer.SerializeToElement(new WidgetConfig[] { null! });
            Reject("Yedek: null widget kaydı reddedilir", () => SettingsBackup.Merge(current, bad, new()), verify);
            bad = SettingsBackup.Create(current, new()); bad.Values["StartLook"] = JsonSerializer.SerializeToElement(new { Folders = (object?)null });
            Reject("Yedek: bozuk Başlat tercihleri reddedilir", () => SettingsBackup.Merge(current, bad, new()), verify);
            bad = SettingsBackup.Create(current, new()); bad.Values["Widgets"] = JsonSerializer.SerializeToElement(new[] { new WidgetConfig { Id = "note1", Type = "clock" } });
            Reject("İçe aktarım: aynı kimlikle farklı türde widget içeriği ezilemez", () => SettingsBackup.Merge(current, bad, new()), verify);
            string invalid = Path.Combine(root, "bad.json"); File.WriteAllText(invalid, "{");
            Reject("Yedek: eksik JSON reddedilir", () => SettingsBackup.Read(invalid), verify);
            using (var stream = File.Create(invalid)) stream.SetLength(SettingsBackup.MaxBytes + 1);
            Reject("Yedek: büyük dosya okunmadan reddedilir", () => SettingsBackup.Read(invalid), verify);

            string autoFolder = Path.Combine(root, "automatic");
            var day = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
            for (int i = 0; i < 13; i++) SettingsBackup.EnsureAutomatic(current, autoFolder, day.AddDays(i));
            verify("Otomatik yedek: yalnızca son 10 gün tutulur", SettingsBackup.List(autoFolder).Count == 10, "");
            string last = SettingsBackup.List(autoFolder)[0]; string original = File.ReadAllText(last);
            current.Accent = "#ABCDEF";
            SettingsBackup.EnsureAutomatic(current, autoFolder, day.AddDays(12));
            verify("Otomatik yedek: aynı gün tekrar yazılmaz", File.ReadAllText(last) == original, "");
            verify("Otomatik yedek: kişisel içerik dosyaya girmez", SettingsBackup.List(autoFolder).All(file => !File.ReadAllText(file).Contains("private-")), "");
            current.AutoSettingsBackup = false;
            SettingsBackup.EnsureAutomatic(current, autoFolder, day.AddDays(13));
            verify("Otomatik yedek: kapalıyken dosya oluşturmaz", SettingsBackup.List(autoFolder).Count == 10, "");
            string restoreFolder = Path.Combine(root, "restore");
            SettingsStore.SaveTo(current, restoreFolder);
            SettingsBackup.StageRestore(current, appearance, appearanceOnly, restoreFolder);
            verify("Geri yükleme: onaydan sonra bile mevcut dosya hemen değiştirilmez", SettingsStore.LoadFrom(Path.Combine(root, "empty")).Accent != "#123456" && JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(restoreFolder, "settings.json")))!.Accent == "#ABCDEF", "");
            current.Shelf.Add("exit-time-change"); SettingsStore.SaveTo(current, restoreFolder);
            var restored = SettingsStore.LoadFrom(restoreFolder);
            verify("Geri yükleme: sonraki açılışta seçilen ayar uygulanır", restored.Accent == "#123456", "");
            verify("Geri yükleme: çıkış sırasında kaydedilen diğer alanlar korunur", restored.Shelf.Contains("exit-time-change") && restored.TourDone && restored.HideTaskbar, "");
            verify("Geri yükleme: önce geri dönüş yedeği oluşturulur", SettingsBackup.List(restoreFolder).Count == 1 && SettingsBackup.Read(SettingsBackup.List(restoreFolder)[0]).Values["Accent"].GetString() == "#ABCDEF", "");
            verify("Geri yükleme: bekleyen işlem tek sefer uygulanır", !File.Exists(Path.Combine(restoreFolder, "settings-restore.pending.json")) && SettingsStore.LoadFrom(restoreFolder).Accent == "#123456" && SettingsBackup.List(restoreFolder).Count == 1, "");
            File.WriteAllText(Path.Combine(restoreFolder, "settings-restore.pending.json"), "{");
            verify("Geri yükleme: bozuk bekleyen işlem mevcut ayarları sıfırlamaz", SettingsStore.LoadFrom(restoreFolder).Accent == "#123456", "");
            File.Delete(Path.Combine(restoreFolder, "settings-restore.pending.json"));
            var undo = SettingsBackup.Read(SettingsBackup.List(restoreFolder)[0]);
            SettingsBackup.StageRestore(restored, undo, appearanceOnly, restoreFolder);
            verify("Geri yükleme: geri dönüş yedeğiyle önceki görünüm geri gelir", SettingsStore.LoadFrom(restoreFolder).Accent == "#ABCDEF", "");
            string blocked = Path.Combine(root, "blocked");
            SettingsStore.SaveTo(current, blocked);
            SettingsBackup.StageRestore(current, appearance, appearanceOnly, blocked);
            File.WriteAllText(SettingsBackup.DirectoryPath(blocked), "klasör oluşturmayı engelle");
            verify("Geri yükleme: geri dönüş yedeği yazılamazsa mevcut ayarlara dokunulmaz", SettingsStore.LoadFrom(blocked).Accent == "#ABCDEF" && SettingsStore.RestoreFailed, "");
            verify("Geri yükleme: başarısız işlem yeniden denemek için korunur", File.Exists(Path.Combine(blocked, "settings-restore.pending.json")), "");
            File.Delete(SettingsBackup.DirectoryPath(blocked));
            SettingsBackup.StageRestore(current, appearance, appearanceOnly, blocked);
            verify("Geri yükleme: başarısız bekleyen işlem yeni onayla güvenle değiştirilebilir", SettingsStore.LoadFrom(blocked).Accent == "#123456", "");
            verify("Yedekleme: geçici yarım dosya bırakılmaz", !Directory.GetFiles(root, "*.tmp", SearchOption.AllDirectories).Any(), "");
        }
        finally { Directory.Delete(root, true); }
    }
    private static void Reject(string name, Action action, Action<string, bool, string> verify)
    {
        bool rejected = false;
        try { action(); } catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException) { rejected = true; }
        verify(name, rejected, "");
    }
}

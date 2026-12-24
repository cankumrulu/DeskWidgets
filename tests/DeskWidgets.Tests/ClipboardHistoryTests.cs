using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskWidgets.Core;
using DeskWidgets.Tools;

internal static class ClipboardHistoryTests
{
    public static void Run(Action<string, bool, string> verify)
    {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { RunCore(verify); } catch (Exception ex) { failure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex); }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); failure?.Throw();
    }
    private static void RunCore(Action<string, bool, string> verify)
    {
        string root = Path.Combine(Path.GetTempPath(), "dw-clipboard-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            DateTime now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Local);
            ClipItem Text(string value, string source = "Editor") => new() { Kind = ClipItem.IsLink(value) ? ClipKind.Link : ClipKind.Text, Text = value, Key = "t:" + value, SourceApp = source, Time = now };
            string folder = Path.Combine(root, "default"); var settings = new AppSettings();
            using (var history = new ClipboardHistoryService(settings, folder, () => now))
            {
                var first = Text("sample-secret-marker"); history.Add(first); history.TogglePin(first); history.Add(Text("temporary-secret"));
                verify("Pano: varsayılan sabitler dahil hiçbir içerik diske yazılmaz", !Directory.Exists(folder), "");
                var options = history.Options; options.PersistPinned = true;
                verify("Pano: açık izinle kalıcı sabitleme etkinleşir", history.ApplyOptions(options), "");
                var store = new ClipboardPinStore(folder);
                verify("Pano: dosya okunabilir metin değil DPAPI korumalıdır", File.Exists(store.FilePath) && !Encoding.UTF8.GetString(File.ReadAllBytes(store.FilePath)).Contains("sample-secret-marker"), "");
                var stored = store.Load();
                verify("Pano: yalnızca sabit içerik kalıcı dosyaya girer", stored.Count == 1 && stored[0].Text == "sample-secret-marker" && stored.All(item => item.Pinned), "");
            }
            using (var reopened = new ClipboardHistoryService(settings, folder, () => now))
            {
                verify("Pano: yeniden açılışta sabit geri gelir, geçici geçmiş gelmez", reopened.Items.Count == 1 && reopened.Items[0].Text == "sample-secret-marker", "");
                reopened.Add(Text("sample-secret-marker"));
                verify("Pano: tekrar kopyalanan sabit çoğalmaz ve sabitliği korunur", reopened.Items.Count == 1 && reopened.Items[0].Pinned, "");
                reopened.TogglePin(reopened.Items[0]);
                verify("Pano: son sabit kaldırılınca kalıcı dosya silinir", !File.Exists(new ClipboardPinStore(folder).FilePath) && reopened.Items.Count == 1, "");
            }
            using (var empty = new ClipboardHistoryService(settings, folder, () => now)) verify("Pano: sabitlemesi kaldırılan içerik yeniden açılışta gelmez", empty.Items.Count == 0, "");
            var limits = new AppSettings { ClipboardOptions = new() { MaxTextItems = 2, MaxImages = 1, MaxPins = 2 } };
            using (var history = new ClipboardHistoryService(limits, Path.Combine(root, "limits"), () => now))
            {
                var pin = Text("pinned"); history.Add(pin); history.TogglePin(pin);
                history.Add(Text("one")); history.Add(Text("two")); history.Add(Text("three"));
                verify("Pano: sayı sınırı en eski sabitsizleri temizler, sabitleri korur", history.Items.Count == 3 && history.Items.Any(item => item.Text == "pinned") && !history.Items.Any(item => item.Text == "one"), "");
                history.Clear(); verify("Pano: normal temizleme sabitleri korur", history.Items.Count == 1 && history.Items[0].Pinned, "");
                var second = Text("second"); history.Add(second); history.TogglePin(second); var third = Text("third"); history.Add(third);
                verify("Pano: sabitleme sınırı aşılmaz", !history.TogglePin(third) && !third.Pinned && history.Items.Count(item => item.Pinned) == 2, "");
                var lower = history.Options; lower.MaxPins = 1;
                verify("Pano: düşük sınır mevcut sabitleri sessizce silmez", !history.ApplyOptions(lower) && history.Items.Count(item => item.Pinned) == 2, "");
                history.SetEnabled(false); verify("Pano: duraklatma ortak kayıt kaynağını durdurur", !history.Add(Text("ignored")) && !history.Enabled, "");
                history.SetEnabled(true);
                var options = history.Options; options.RetentionMinutes = 15; history.ApplyOptions(options); now = now.AddMinutes(16); history.Prune();
                verify("Pano: süre sınırı sabitsizleri siler, sabitler kalır", history.Items.Count == 2 && history.Items.All(item => item.Pinned), "");
                history.DeleteAll(); verify("Pano: tümünü temizleme sabitleri de kaldırır", history.Items.Count == 0, "");
            }
            var privacySettings = new AppSettings();
            using (var history = new ClipboardHistoryService(privacySettings, Path.Combine(root, "privacy"), () => now))
            {
                var link = Text("https://example.invalid/private"); history.Add(link); history.TogglePin(link); history.Add(Text("plain", "SafeApp"));
                var options = history.Options; options.CaptureLinks = false;
                history.ApplyOptions(options);
                verify("Pano gizliliği: kapatılan türün eski sabiti de kaldırılır", !history.Items.Any(item => item.Kind == ClipKind.Link) && !history.Add(Text("https://example.invalid/new")), "");
                options = history.Options; options.ExcludedApps.Add("SafeApp.exe"); history.ApplyOptions(options);
                verify("Pano gizliliği: uygulama adı exe ve harf farkıyla eşleşir", history.Items.Count == 0 && !history.Add(Text("excluded", "safeapp")), "");
                history.Add(Text("unknown", "")); options = history.Options; options.IgnoreUnknownSource = true; history.ApplyOptions(options);
                verify("Pano gizliliği: bilinmeyen kaynaklar isteğe bağlı dışlanır", history.Items.Count == 0 && !history.Add(Text("unknown2", "")), "");
                var invalid = history.Options; invalid.ExcludedApps.Add(@"C:\private\app.exe");
                verify("Pano gizliliği: işlem adı yerine dosya yolu reddedilir", !history.ApplyOptions(invalid), "");
            }
            foreach (string format in new[] { "ExcludeClipboardContentFromMonitorProcessing", "Clipboard Viewer Ignore" })
            { var data = new DataObject(); data.SetData(format, new MemoryStream(new byte[4])); verify("Pano gizliliği: özel içerik işareti atlanır · " + format, ClipboardPrivacy.IsPrivate(data), ""); }
            using (var flag = new MemoryStream(new byte[4]))
            {
                flag.Position = 2; var data = new DataObject(); data.SetData("CanIncludeInClipboardHistory", flag);
                verify("Pano gizliliği: geçmişe alma bayrağına uyulur, akış konumu korunur", ClipboardPrivacy.IsPrivate(data) && flag.Position == 2, "");
            }
            var allowed = new DataObject(); allowed.SetData("CanIncludeInClipboardHistory", new byte[] { 1, 0, 0, 0 });
            verify("Pano gizliliği: izin verilen normal veri özel sanılmaz", !ClipboardPrivacy.IsPrivate(allowed), "");
            var malformed = new DataObject(); malformed.SetData("CanIncludeInClipboardHistory", new byte[] { 0 });
            verify("Pano gizliliği: okunamayan gizlilik bayrağı güvenli biçimde dışlanır", ClipboardPrivacy.IsPrivate(malformed), "");
            string imageFolder = Path.Combine(root, "images"); var imageSettings = new AppSettings { ClipboardOptions = new() { PersistPinned = true } };
            var image = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[16], 8); image.Freeze();
            using (var history = new ClipboardHistoryService(imageSettings, imageFolder, () => now))
            {
                var item = new ClipItem { Kind = ClipKind.Image, Image = image, Key = "i:" + ClipboardHistoryService.Fingerprint(image), SourceApp = "Painter", Time = now };
                history.Add(item); verify("Pano: resim açık izinle kalıcı sabitlenir", history.TogglePin(item), "");
            }
            using (var history = new ClipboardHistoryService(imageSettings, imageFolder, () => now))
            {
                verify("Pano: şifreli resim yeniden açılışta geri gelir", history.Items is [{ Kind: ClipKind.Image, Pinned: true, Image.PixelWidth: 2 }], "");
                var options = history.Options; options.PersistPinned = false;
                verify("Pano: kalıcılığı kapatma dosyayı siler, oturum sabitini korur", history.ApplyOptions(options) && history.Items.Count == 1 && !File.Exists(new ClipboardPinStore(imageFolder).FilePath), "");
            }
            string broken = Path.Combine(root, "broken"); Directory.CreateDirectory(broken); string brokenFile = new ClipboardPinStore(broken).FilePath; File.WriteAllText(brokenFile, "not-a-dpapi-file");
            var brokenSettings = new AppSettings { ClipboardOptions = new() { PersistPinned = true } };
            using (var history = new ClipboardHistoryService(brokenSettings, broken, () => now))
            {
                var item = Text("new pin"); history.Add(item);
                verify("Pano: okunamayan dosyanın üzerine yeni sabit yazılmaz", !history.TogglePin(item) && !item.Pinned && File.ReadAllText(brokenFile) == "not-a-dpapi-file", "");
                verify("Pano: açık temizleme bozuk dosyayı güvenle kaldırır", history.DeleteAll() && !File.Exists(brokenFile), "");
                history.Add(item); verify("Pano: temizlemeden sonra kalıcı kayıt yeniden çalışır", history.TogglePin(item), "");
            }
            string blocked = Path.Combine(root, "blocked"); File.WriteAllText(blocked, "blocked");
            using (var history = new ClipboardHistoryService(new AppSettings { ClipboardOptions = new() { PersistPinned = true } }, blocked, () => now))
            {
                var item = Text("cannot-save"); history.Add(item);
                verify("Pano: yazılamayan konumda başarısız sabitleme geri alınır", !history.TogglePin(item) && !item.Pinned && history.Problem is not null, "");
            }
            verify("Pano: şifresiz geçici dosya bırakılmaz", !Directory.GetFiles(root, "*.tmp", SearchOption.AllDirectories).Any(), "");
            var backup = SettingsBackup.Create(imageSettings, new(Personal: true));
            verify("Pano: içerikler ve kalıcılık tercihi ayar yedeğine dahil edilmez", !backup.Values.Keys.Any(key => key.StartsWith("Clipboard", StringComparison.Ordinal)), "");
        }
        finally { Directory.Delete(root, true); }
    }
}

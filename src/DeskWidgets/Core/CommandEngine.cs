using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.Note;
using DeskWidgets.Widgets.Todo;

using DeskWidgets.Widgets.Robot;

namespace DeskWidgets.Core;

/// <summary>Komut kutusundaki bir satır.</summary>
public sealed record Command(string Icon, string Title, string Detail, Action Run)
{
    public CommandReference? Reference { get; init; }
    public bool IsExample { get; init; }
    /// <summary>Satır bir uygulama, dosya ya da klasör açıyorsa kimliği (AppsFolder adı ya da yol); sabitlenebilir.</summary>
    public string? Target { get; init; }
}

/// <summary>Yazılan metni komut önerilerine çevirir. Öneri yalnızca Enter ya da tıklamayla çalışır.</summary>
public sealed partial class CommandEngine
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly IReadOnlyDictionary<string, string> EnglishCommands = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["remind"] = "hatırlat", ["note"] = "not", ["task"] = "yap", ["find"] = "bul",
        ["search"] = "ara", ["download"] = "indir", ["convert"] = "çevir"
    };
    private static readonly IReadOnlyDictionary<string, string> EnglishDays = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["today"] = "bugün", ["tomorrow"] = "yarın", ["monday"] = "pazartesi", ["tuesday"] = "salı",
        ["wednesday"] = "çarşamba", ["thursday"] = "perşembe", ["friday"] = "cuma", ["saturday"] = "cumartesi", ["sunday"] = "pazar"
    };
    private static string EnglishPrefix(string text, IReadOnlyDictionary<string, string> aliases, bool requireArgument = false)
    {
        int space = text.IndexOf(' ');
        if (requireArgument && space < 0) return text;
        string word = space < 0 ? text : text[..space];
        return aliases.TryGetValue(word, out var canonical) ? canonical + (space < 0 ? "" : text[space..]) : text;
    }
    private readonly WidgetManager _manager;
    private readonly AssistantService _assistant;

    public CommandEngine(WidgetManager manager, AssistantService assistant) : this(manager, assistant, manager.Save) { }

    internal CommandEngine(WidgetManager manager, AssistantService assistant, Action save,
        Action<CommandLink>? launch = null, Action<string>? notify = null)
    {
        _manager = manager;
        _assistant = assistant;
        Library = new CommandLibrary(manager.Settings, save, launch);
        _notify = notify ?? (message => ToastWindow.Show(L.T("Komut kutusu"), message));
    }

    /// <summary>Komut kutusu açılırken Explorer'da ya da masaüstünde seçili olan dosyalar.</summary>
    /// <remarks>null: seçim henüz okunuyor.</remarks>
    public IReadOnlyList<string>? Selection { get; set; } = Array.Empty<string>();

    private IEnumerable<Command> Conversions(string argument)
    {
        argument = EnglishPrefix(argument, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            { ["resize"] = "küçült", ["split"] = "böl", ["merge"] = "birleştir" });
        // Seçim okunmadan "en son resim" önerilirse hızlı bir Enter yanlış dosyayı çevirir.
        if (Selection is null) return new[] { new Command("\uE91B", L.T("Seçili dosya okunuyor…"), L.T("Bir an bekle"), () => { }) };
        var images = Selection.Where(FileConverter.IsImage).ToList();
        var videos = Selection.Where(GifConverter.IsVideo).ToList();
        var pdfs = Selection.Where(PdfTools.IsPdf).ToList();
        var documents = Selection.Where(OfficeConverter.IsDocument).ToList();
        // "çevir zip", "çevir mp3 / m4a / wav", "çevir mp4".
        var word = argument.Trim().ToLowerInvariant();
        if (word is "zip" or "mp3" or "m4a" or "wav" or "mp4") return Media(word);
        // "çevir word", ya da yalnızca PDF seçiliyken "çevir": PDF → Word.
        if (argument.Length > 0 && IsStartOf(argument, "word")) return ToWord(pdfs);
        // Yalnızca belge seçiliyken "çevir" ya da "çevir pdf": belge → PDF.
        if (documents.Count > 0 && images.Count == 0 && (argument.Length == 0 || IsStartOf(argument, "pdf"))) return ToPdf(documents);
        // "çevir böl / birleştir", ya da yalnızca PDF seçiliyken "çevir".
        if (argument.Length > 0 ? IsStartOf(argument, "böl") || IsStartOf(argument, "birleştir") : pdfs.Count > 0 && images.Count == 0 && videos.Count == 0)
            return argument.Length == 0 ? Pdf(argument, pdfs).Concat(ToWord(pdfs.ToList())) : Pdf(argument, pdfs);
        // "çevir gif", ya da yalnızca video seçiliyken "çevir": GIF.
        if (argument.StartsWith("g", StringComparison.OrdinalIgnoreCase) || (argument.Length == 0 && images.Count == 0 && videos.Count > 0))
            return Gif(videos);
        var source = "Seçili dosya";
        if (images.Count == 0 && ConvertCommand.Latest() is { } latest)
        {
            images.Add(latest);
            source = $"En son resim  ·  {Path.GetFileName(Path.GetDirectoryName(latest))}";
        }
        return ConvertCommand.Options(argument, images, _manager.Settings.ConvertQuality)
            .Select(option => new Command("\uE91B", option.Title, L.F($"{source}  ·  yeni dosya olur"), async () =>
            {
                var made = await Task.Run(option.Run);
                ToastWindow.Show(made.Count > 0 ? L.T("Dönüştürüldü") : L.T("Dönüştürülemedi"),
                    made.Count == 1 ? L.F($"{Path.GetFileName(made[0])} kaynağın yanında oluşturuldu.")
                    : made.Count > 1 ? L.F($"{made.Count} yeni dosya oluşturuldu.") : L.T("Resim okunamadı ya da yeni dosya yazılamadı."));
            }));
    }

    private IEnumerable<Command> Media(string format)
    {
        var files = (Selection ?? Array.Empty<string>()).Where(path => format == "zip" ? File.Exists(path) || Directory.Exists(path)
            : GifConverter.IsVideo(path) || (format != "mp4" && MediaConverter.IsAudio(path))).ToList();
        // Seçim yoksa ses ve video işleri en son videoyu alır; sıkıştırma yalnızca seçimle.
        if (files.Count == 0 && format != "zip" && ConvertCommand.Latest(wanted: GifConverter.IsVideo) is { } latest) files.Add(latest);
        if (files.Count == 0) yield break;
        var what = files.Count == 1 ? Path.GetFileName(files[0]) : $"{files.Count} dosya";
        yield return new Command("\uE8B7", format == "zip" ? L.F($"ZIP yap: {what}") : L.F($"{format.ToUpperInvariant()} yap: {what}"),
            L.T("Yeni dosya olur"), () => _ = MediaConverter.ConvertWithToastAsync(files, format));
    }

    private static IEnumerable<Command> ToPdf(List<string> documents)
    {
        var what = documents.Count == 1 ? Path.GetFileName(documents[0]) : $"{documents.Count} belge";
        yield return new Command("\uE8A5", L.F($"PDF yap: {what}"), L.T("Office ile  ·  yeni dosya olur"),
            () => _ = OfficeConverter.ConvertWithToastAsync(documents));
    }

    private static IEnumerable<Command> ToWord(List<string> pdfs)
    {
        if (pdfs.Count == 0 && ConvertCommand.Latest(wanted: PdfTools.IsPdf) is { } latest) pdfs.Add(latest);
        if (pdfs.Count == 0) yield break;
        var what = pdfs.Count == 1 ? Path.GetFileName(pdfs[0]) : $"{pdfs.Count} PDF";
        yield return new Command("\uE8A5", L.F($"Word'e çevir: {what}"), L.T("Karmaşık sayfalarda düzen bozulabilir  ·  yeni dosya olur"),
            () => _ = OfficeConverter.ConvertWithToastAsync(pdfs));
    }

    private static bool IsStartOf(string typed, string word) => word.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase);

    private static IEnumerable<Command> Pdf(string argument, List<string> pdfs)
    {
        var source = "Seçili PDF";
        // Birleştirme yalnızca seçimle; bölme seçim yoksa en son PDF'i alır.
        if (pdfs.Count == 0 && IsStartOf(argument, "böl") && ConvertCommand.Latest(wanted: PdfTools.IsPdf) is { } latest)
        {
            pdfs.Add(latest);
            source = $"En son PDF  ·  {Path.GetFileName(Path.GetDirectoryName(latest))}";
        }
        if (pdfs.Count == 1 && (argument.Length == 0 || IsStartOf(argument, "böl")))
            yield return new Command("\uE8A5", L.F($"Sayfalara böl: {Path.GetFileName(pdfs[0])}"), L.F($"{source}  ·  yeni klasör olur"),
                () => _ = PdfTools.SplitWithToastAsync(pdfs[0]));
        if (pdfs.Count > 1 && (argument.Length == 0 || IsStartOf(argument, "birleştir")))
        {
            // Explorer seçim sırasını korumaz; ada göre birleştirilir.
            var ordered = pdfs.OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase).ToList();
            yield return new Command("\uE8A5", L.F($"{ordered.Count} PDF'i birleştir"), L.F($"Ada göre sırayla, {Path.GetFileName(ordered[0])} ilk  ·  yeni dosya olur"),
                () => _ = PdfTools.MergeWithToastAsync(ordered));
        }
    }

    private static IEnumerable<Command> Gif(List<string> videos)
    {
        var source = "Seçili video";
        if (videos.Count == 0 && ConvertCommand.Latest(wanted: GifConverter.IsVideo) is { } latest)
        {
            videos.Add(latest);
            source = $"En son video  ·  {Path.GetFileName(Path.GetDirectoryName(latest))}";
        }
        if (videos.Count == 0) yield break;
        var what = videos.Count == 1 ? Path.GetFileName(videos[0]) : $"{videos.Count} video";
        yield return new Command("\uE714", L.F($"GIF yap: {what}"), L.F($"{source}  ·  ilk {GifConverter.Seconds} saniye  ·  yeni dosya olur"),
            () => _ = GifConverter.ConvertWithToastAsync(videos));
    }

    private IReadOnlyList<Command> QueryCore(string input, IReadOnlyList<InstalledApp> apps, int limit)
    {
        var text = EnglishPrefix(input.Trim(), EnglishCommands, requireArgument: true);
        if (text.Length == 0) return Examples();

        var results = new List<Command>();

        if (Calculator.Evaluate(text) is { } value)
        {
            var formatted = value.ToString("#,0.##########", Tr);
            results.Add(new Command("", L.F($"= {formatted}"), L.T("Enter: sonucu kopyala"),
                () => Clipboard.SetDataObject(value.ToString("0.##########", Tr), true)));
        }

        var (word, rest) = Split(text);
        switch (word)
        {
            case "hatırlat" or "h" when ParseDated(rest, DateTime.Now) is var (when, message):
                var day = when.Date == DateTime.Today ? "" : when.Date == DateTime.Today.AddDays(1) ? L.T("yarın ") : $"{when.ToString("d MMM", L.Culture)} ";
                results.Add(new Command("", L.F($"Hatırlat: {message}"), L.F($"{day}saat {when:HH:mm}"),
                    () => _assistant.AddReminder(when, message)));
                break;
            case "not" or "n" when rest.Length > 0:
                results.Add(new Command("", L.F($"Nota ekle: {rest}"), L.T("Not widget'ı"), () => Widget<NoteWidget>("note")?.Append(rest)));
                break;
            case "yap" or "y" when rest.Length > 0:
                results.Add(new Command("", L.F($"Görev ekle: {rest}"), L.T("Yapılacaklar widget'ı"), () => Widget<TodoWidget>("todo")?.AddItem(rest)));
                break;
            case "bul" or "dosya" or "d" when rest.Length > 0:
                // Dosya modu: yalnızca dosya sonuçları, daha fazla.
                var found = FileIndex.Search(FileIndex.Ready, rest, 8);
                results.AddRange(found.Select(FileCommand));
                if (found.Count == 0)
                    results.Add(new Command("\uE721", FileIndex.Ready.Count == 0 ? L.T("Dosyalar taranıyor…") : L.F($"\"{rest}\" bulunamadı"),
                        L.T("Masaüstü, Belgeler, İndirilenler, Resimler, Videolar, Müzik"), () => { }));
                return results;
            case "çevir":
                results.AddRange(Conversions(rest));
                if (results.Count == 0)
                    results.Add(new Command("\uE91B", L.T("Dönüştürülecek dosya bulunamadı"), L.T("png · jpg · pdf · küçült 1280 · gif (video) · böl, birleştir (PDF)"), () => { }));
                return results;
            case "ara" or "g" when rest.Length > 0:
                results.Add(Search(rest));
                break;
        }

        // Bağlantı yapıştırılınca ya da "indir <bağlantı>" yazılınca indirici önerilir.
        var link = word == "indir" ? rest : text;
        if (Downloader.IsWebUrl(link))
            results.Add(new Command("\uE896", L.T("Bu bağlantıyı indir"), L.T("İndirici: video ya da ses"), () => DownloadWindow.Open(_manager, link.Trim())));
        AddBuiltIns(results, text);
        AddClipboardTools(results, text);

        results.AddRange(RankApps(apps, text, _manager.Settings.LearnAppSearch, DateTime.Now)
            .Take(6)
            .Select(a => new Command("", a.Name, L.T("Uygulamayı aç"),
                () => OpenApp(a)) { Target = a.Id }));

        // Windows ayar sayfaları.
        if (text.Length >= 2)
            results.AddRange(WindowsSettings.Pages
                .Where(p => Contains(p.Name, text) || (text.Length >= 3 && Contains(p.Words, text)))
                .OrderByDescending(p => p.Name.StartsWith(text, true, Tr))
                .Take(3)
                .Select(p => new Command("\uE713", p.Name, L.T("Windows ayarı"), () => Start(p.Uri))));

        // Çalıştır penceresi gibi: tam yol ya da program adı (regedit, cmd, services.msc).
        if (Runnable(text) is { } program)
            results.Add(new Command("\uE756", L.F($"Çalıştır: {text}"), program, () => Start(program)) { Target = program });

        // Dosya adıyla da eşleşenler (en fazla 3), uygulamalardan sonra ve web aramasından önce.
        if (text.Length >= 3)
            results.AddRange(FileIndex.Search(FileIndex.Ready, text, 3).Select(FileCommand));

        if (results.Count == 0 || word is not ("ara" or "g")) results.Add(Search(text));
        return results.Take(limit).ToList();
    }

    /// <summary>Yazılan şey var olan bir yol ya da bilinen bir program adıysa tam yolu.</summary>
    public static string? Runnable(string text)
    {
        if (text.Length < 2 || text.StartsWith(@"\\", StringComparison.Ordinal) || text.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
        if (Path.IsPathFullyQualified(text)) return File.Exists(text) || Directory.Exists(text) ? text : null;
        if (text.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        var names = Path.HasExtension(text) ? new[] { text } : new[] { text + ".exe", text + ".msc", text + ".cpl" };
        var folders = new[] { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) };
        return folders.SelectMany(folder => names.Select(n => Path.Combine(folder, n)))
            .FirstOrDefault(path => Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".msc" or ".cpl" && File.Exists(path));
    }

    /// <summary>Tam ad önce, sonra adın başıyla eşleşenler; aynı düzeyde sık ve yeni açılan öne geçer.</summary>
    internal static IEnumerable<InstalledApp> RankApps(IEnumerable<InstalledApp> apps, string text, bool learn, DateTime now)
    {
        bool Starts(string name) => name.StartsWith(text, true, Tr) || name.StartsWith(text, StringComparison.OrdinalIgnoreCase);
        return apps.Where(a => Contains(a.Name, text))
            .OrderByDescending(a => Starts(a.Name) && a.Name.Length == text.Length)
            .ThenByDescending(a => Starts(a.Name))
            .ThenByDescending(a => learn ? AppLearning.Score(a.Id, now) : 0)
            .ThenBy(a => a.Name.Length);
    }

    private void OpenApp(InstalledApp app)
    {
        // Hedefi silinmiş bir kısayol ya da başlatılamayan uygulama sayılmaz.
        bool missing = app.Target.Length > 0 && Path.IsPathFullyQualified(app.Target) && !File.Exists(app.Target) && !Directory.Exists(app.Target);
        if (Start("explorer.exe", $"shell:AppsFolder\\{app.Id}") && !missing && _manager.Settings.LearnAppSearch)
            AppLearning.Record(app.Id);
    }

    private static Command FileCommand(FileEntry file)
    {
        var parent = Path.GetDirectoryName(file.Path) ?? "";
        var where = Path.GetFileName(parent) is { Length: > 0 } leaf ? leaf : parent;
        return new Command(file.IsFolder ? "\uE8B7" : "\uE8A5", file.Name, L.F($"{(file.IsFolder ? "Klasör" : "Dosya")}  ·  {where}  ·  {file.Modified:d MMM yyyy}"),
            () => Start(file.Path)) { Target = file.Path };
    }

    private void AddBuiltIns(List<Command> results, string text)
    {
        var builtIns = new List<Command>
        {
            new("", L.T("Widget'ları gizle / göster"), Shortcuts.Text(Shortcuts.Hide), () => _manager.SetHidden(!_manager.Hidden)),
            new("", L.T("Paneli aç"), L.T("Widget, görünüm ve ayarlar"), () => PanelWindow.Open(_manager)),
            new("\uE765", L.T("Kısayollar"), L.T("Klavye kısayollarını kendine göre değiştir"), () => PanelWindow.OpenShortcuts(_manager)),
            new("", L.T("Widget'ları hizala"), L.T("Sütunlar halinde diz"), _manager.Arrange),
            new("", _assistant.KeepAwake ? L.T("Uyanık tutmayı kapat") : L.T("Uyanık tut"),
                L.T("Ekran kapanmasın, bilgisayar uyumasın"), () =>
                {
                    if (!_assistant.SetKeepAwake(!_assistant.KeepAwake)) return;
                    ToastWindow.Show(L.T("Uyanık tut"), _assistant.KeepAwake ? L.T("Açık: ekran kapanmayacak, ekran koruyucu başlamayacak.") : L.T("Kapalı."));
                }),
            new("\uE80F", L.T("Başlat paneli"), Shortcuts.Lead(Shortcuts.Start) + L.T("sabitlenenler, tüm uygulamalar, güç düğmeleri"), StartPanel.Toggle),
            new("\uE91B", L.T("Duvar kâğıdı"), L.T("Resim, GIF ya da video duvar kâğıdı"), () => WallpaperWindow.Open(_manager)),
            new("\uE71D", L.T("Üst panel"), Shortcuts.Lead(Shortcuts.Panel) + L.T("müzik, takvim, pano, raf, ekran görüntüleri, denetim"), () => IslandWindow.Toggle()),
            new("\uE8F1", L.T("Raf"), Shortcuts.Lead(Shortcuts.Shelf) + L.T("dosyaları geçici olarak bırak, sürükle, kopyala, taşı"), () => ShelfWindow.Toggle(_manager)),
            new("\uE7C8", L.T("Ekran görüntüleri paneli"), L.T("Son görüntüler; kopyala, aç, JPG'ye çevir, rafa ekle"), () => ScreenPanel.Toggle(_manager)),
            new("\uE722", L.T("Ekran görüntüsü al"), Shortcuts.Lead(Shortcuts.Capture) + L.T("panoya ve Resimler klasörüne"), () => _ = ScreenTools.CaptureAsync()),
            new("\uE8D2", L.T("Ekrandaki yazıyı oku (OCR)"), Shortcuts.Lead(Shortcuts.Ocr) + L.T("seçilen bölgenin metnini kopyala"), () => _ = ScreenTools.ReadTextAsync()),
            new("\uEF3C", L.T("Renk seç"), L.T("Ekrandaki bir noktanın renk kodunu kopyala"), () => _ = ScreenTools.PickColorAsync()),
            new("\uE718", L.T("Ekran parçasını iğnele"), L.T("Seçtiğin bölge üstte asılı kalsın"), () => _ = ScreenTools.PinAsync()),
            new("\uE838", L.T("Ekran görüntüleri klasörü"), L.T("Resimler\\DeskWidgets"), ScreenTools.OpenFolder),
            new("\uE72E", L.T("Bilgisayarı kilitle"), L.T("Kilit ekranına geç"), () => LockWorkStation()),
            new("\uE737", _manager.Settings.HideTaskbar ? L.T("Görev çubuğunu göster") : L.T("Görev çubuğunu gizle"), L.T("Windows görev çubuğu"),
                () => _manager.SetHideTaskbar(!_manager.Settings.HideTaskbar)),
            new("\uE894", L.T("Masaüstünü topla"), L.T("Temizlik robotu dosyaları klasörlere ayırır"), () => Widget<RobotWidget>("robot")?.Ask()),
            new("\uE7E8", L.T("DeskWidgets'tan çık"), L.T("Uygulamayı kapat"), () => _manager.Exit()),
            new("\uE80F", _manager.Settings.TopBar ? L.T("Üst çubuğu gizle") : L.T("Üst çubuğu göster"), L.T("Ekranın üstündeki çubuk"),
                () => _manager.SetTopBar(!_manager.Settings.TopBar)),
            new("\uE7ED", L.T("Odak modu"), Shortcuts.Lead(Shortcuts.Focus) + L.T("25 dk Pomodoro, sade üst çubuk, sessiz bildirimler"), FocusMode.Toggle),
            new("\uE91B", L.T("Sinematik masaüstü"), Shortcuts.Lead(Shortcuts.Cinema) + L.T("her şeyi gizle; masaüstüne çift tıklayınca da olur"), () => _manager.SetCinema(!_manager.Cinema)),
            PhoneCommand(),
            new("\uE896", L.T("Telefondan al (QR)"), L.T("telefondaki dosya, fotoğraf ya da metin bilgisayara gelsin"), PhoneShare.Receive),
        };
        var ids = new[] { "toggle-widgets", "settings", "shortcuts", "arrange", "awake", "start", "wallpaper", "island", "shelf", "screens", "capture", "ocr", "color", "pin", "screens-folder", "lock", "taskbar", "tidy", "exit", "topbar", "focus", "cinema", "phone", "phone-receive" };
        for (int i = 0; i < ids.Length; i++)
        {
            var reference = new CommandReference("builtin", ids[i], builtIns[i].Title);
            if (CommandLibrary.ValidReference(reference)) builtIns[i] = builtIns[i] with { Reference = reference };
        }
        builtIns.Add(new Command("\uE713", L.T("Komutlarım"), L.T("Takma adlar, birlikte açma komutları, favoriler ve geçmiş"), () => OpenLibrary()));
        builtIns.Add(new Command("\uE737", L.T("Çalışma alanları"), L.T("Pencere konumlarını ve ekranlarını kaydet veya geri yükle"), () => WorkspaceWindow.Open(_manager))
            { Reference = new CommandReference("builtin", "workspaces", L.T("Çalışma alanları")) });
        builtIns.AddRange(_manager.Settings.Profiles.Keys.Select(name =>
            new Command("", L.F($"Düzen: {name}"), L.T("Bu düzene geç"), () => _manager.ApplyProfile(name))));
        builtIns.AddRange(_manager.Settings.Reminders.OrderBy(r => r.When).Select(r =>
            new Command("", L.F($"Hatırlatıcıyı sil: {r.Text}"), L.F($"{r.When:d MMM HH:mm}"), () => _assistant.RemoveReminder(r))));

        results.AddRange(builtIns.Where(c => Contains(c.Title, text)));
    }

    /// <summary>Komut kutusu açılırken dosya seçiliyse onu, değilse seçme penceresini açar.</summary>
    private Command PhoneCommand()
    {
        var selected = Selection ?? Array.Empty<string>();
        return new("\uE8EA", L.T("Telefona gönder (QR)"), Shortcuts.Lead(Shortcuts.Phone) + (selected.Count switch
        {
            0 => L.T("dosya, klasör ya da panodaki"),
            1 => Path.GetFileName(selected[0]),
            _ => L.F($"{selected.Count} dosya"),
        }), () => { if (selected.Count > 0) _ = PhoneShare.ShowForAsync(selected); else PhoneShare.Choose(); });
    }

    /// <summary>Panodaki metin üzerinde çalışan komutlar.</summary>
    private static void AddClipboardTools(List<Command> results, string text)
    {
        var names = new[] { L.T("Panoyu BÜYÜK HARF yap"), L.T("Panoyu küçük harf yap"), L.T("Panoyu tek satır yap"), L.T("Panodaki metni say") };
        if (!names.Any(n => Contains(n, text)) || !Clipboard.ContainsText()) return;
        var content = Clipboard.GetText();

        void Add(string name, Func<string> transform)
        {
            if (!Contains(name, text)) return;
            results.Add(new Command("\uE8C8", name, L.T("Sonuç panoya yazılır"), () =>
            {
                Clipboard.SetDataObject(transform(), true);
                ToastWindow.Show(L.T("Pano güncellendi"), name);
            }));
        }

        Add(names[0], () => content.ToUpper(Tr));
        Add(names[1], () => content.ToLower(Tr));
        Add(names[2], () => string.Join(" ", content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

        if (Contains(names[3], text))
        {
            var words = content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
            results.Add(new Command("\uE8EF", names[3], L.F($"{words} kelime, {content.Length} karakter"), () => { }));
        }
    }

    private static IReadOnlyList<Command> Examples() => new[]
    {
        new Command("", L.T("spotify"), L.T("Uygulama adı yazıp aç"), () => { }),
        new Command("", "250*18%", L.T("Hesap makinesi"), () => { }),
        new Command("", L.T("hatırlat 10 çayı al"), L.T("10 dakika sonra bildirim (ya da: hatırlat 18:30 spor, hatırlat yarın 09:00 toplantı)"), () => { }),
        new Command("", L.T("not … / yap …"), L.T("Nota ya da görev listesine ekle"), () => { }),
        new Command("\uE721", L.T("ara …"), L.T("Web'de ara"), () => { }),
        new Command("\uE896", L.T("indir <bağlantı>"), L.T("Video ya da ses indir (bağlantıyı yapıştırman da yeter)"), () => { }),
        new Command("\uE8A5", L.T("bul …"), L.T("Masaüstü, Belgeler, İndirilenler ve Resimler'de dosya ara (ya da doğrudan dosya adını yaz)"), () => { }),
        new Command("\uE91B", L.T("çevir png"), L.T("Seçili ya da en son resmi çevir (jpg, pdf, küçült 1280; videodan gif; PDF için böl, birleştir)"), () => { }),
        new Command("\uE722", L.T("ekran · renk · pano"), L.T("Ekran araçları ve pano metni komutları"), () => { }),
    };

    private static readonly (string[] Names, DayOfWeek Day)[] Weekdays =
    {
        (new[] { "pazartesi", "pzt" }, DayOfWeek.Monday), (new[] { "salı", "sal" }, DayOfWeek.Tuesday),
        (new[] { "çarşamba", "çar" }, DayOfWeek.Wednesday), (new[] { "perşembe", "per" }, DayOfWeek.Thursday),
        (new[] { "cuma", "cum" }, DayOfWeek.Friday), (new[] { "cumartesi", "cmt" }, DayOfWeek.Saturday),
        (new[] { "pazar", "paz" }, DayOfWeek.Sunday),
    };

    /// <summary>
    /// Gün belirten hatırlatıcılar: "yarın 09:00 toplantı", "cuma 14:00 doktor", "24.12 20:00 yemek".
    /// Gün yoksa, takvimde ileri bir gün seçiliyse "18:30 spor" o güne eklenir; aksi halde <see cref="ParseReminder"/>.
    /// </summary>
    public static (DateTime When, string Message)? ParseDated(string text, DateTime now, DateTime? selectedDay = null)
    {
        text = text.Trim();
        text = EnglishPrefix(text, EnglishDays);
        var first = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var rest = first.Length > 1 ? first[1] : "";
        var word = first.Length > 0 ? first[0].ToLower(Tr) : "";

        DateTime? day = word switch
        {
            "bugün" => now.Date,
            "yarın" => now.Date.AddDays(1),
            _ => Weekdays.Where(w => w.Names.Contains(word)).Select(w => (DateTime?)NextWeekday(now, w.Day)).FirstOrDefault(),
        };

        // 24.12 ya da 24.12.2026 — ardından mutlaka SS:DD gelir, böylece "18.30 spor" saat olarak kalır.
        var date = Regex.Match(text, @"^(\d{1,2})\.(\d{1,2})(?:\.(\d{4}))?\s+(\d{1,2}:\d{2}.*)$");
        if (day is null && date.Success)
        {
            int d = int.Parse(date.Groups[1].Value), m = int.Parse(date.Groups[2].Value);
            int year = date.Groups[3].Success ? int.Parse(date.Groups[3].Value) : now.Year;
            if (year is >= 2000 and <= 2100 && m is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(year, m))
            {
                var candidate = new DateTime(year, m, d);
                if (!date.Groups[3].Success && candidate < now.Date) candidate = candidate.AddYears(1);
                day = candidate;
                rest = date.Groups[4].Value;
            }
        }

        // Seçili güne yalnızca saat yazılmışsa eklenir; "5 çay" gibi göreli süre hep şimdiden sayılır.
        if (day is null && selectedDay is { } chosen && chosen.Date > now.Date && Regex.IsMatch(text, @"^\d{1,2}[:.]\d{2}(\s|$)"))
        {
            day = chosen.Date;
            rest = text;
        }
        if (day is null) return ParseReminder(text, now);

        var time = Regex.Match(rest, @"^(\d{1,2})[:.](\d{2})(?:\s+(.*))?$");
        if (!time.Success) return null;
        int hour = int.Parse(time.Groups[1].Value), minute = int.Parse(time.Groups[2].Value);
        if (hour > 23 || minute > 59) return null;
        var when = day.Value.AddHours(hour).AddMinutes(minute);
        // Bugün adı geçen bir günün saati geçmişse (ör. "cuma", bugün cuma) bir sonraki haftaya kayar.
        if (when <= now && Weekdays.Any(w => w.Names.Contains(word))) when = when.AddDays(7);
        if (when <= now) return null;
        var message = time.Groups[3].Value.Trim();
        return (when, message.Length > 0 ? message : "Hatırlatma");
    }

    private static DateTime NextWeekday(DateTime now, DayOfWeek target) =>
        now.Date.AddDays(((int)target - (int)now.DayOfWeek + 7) % 7);

    /// <summary>"10 çay", "10dk çay", "2sa toplantı" ya da "18:30 spor".</summary>
    public static (DateTime When, string Message)? ParseReminder(string text, DateTime now)
    {
        var match = Regex.Match(text, @"^(?:(\d{1,2})[:.](\d{2})|(\d{1,4})\s*(sa|saat|dk|dakika|h|hours?|min|mins|minutes?)?)(?:\s+(.*))?$",
            RegexOptions.IgnoreCase);
        if (!match.Success) return null;

        DateTime when;
        if (match.Groups[1].Success)
        {
            int hour = int.Parse(match.Groups[1].Value), minute = int.Parse(match.Groups[2].Value);
            if (hour > 23 || minute > 59) return null;
            when = now.Date.AddHours(hour).AddMinutes(minute);
            if (when <= now) when = when.AddDays(1);
        }
        else
        {
            int amount = int.Parse(match.Groups[3].Value);
            if (amount == 0) return null;
            when = (match.Groups[4].Value.StartsWith("sa", StringComparison.OrdinalIgnoreCase) || match.Groups[4].Value.StartsWith("h", StringComparison.OrdinalIgnoreCase))
                ? now.AddHours(amount)
                : now.AddMinutes(amount);
        }

        var message = match.Groups[5].Value.Trim();
        return (when, message.Length > 0 ? message : "Süre doldu");
    }

    private static (string Word, string Argument) Split(string text)
    {
        int space = text.IndexOf(' ');
        return space < 0 ? (text.ToLower(Tr), "") : (text[..space].ToLower(Tr), text[(space + 1)..].Trim());
    }

    private static bool Contains(string source, string part) =>
        Tr.CompareInfo.IndexOf(source, part, CompareOptions.IgnoreCase) >= 0 ||
        source.Contains(part, StringComparison.OrdinalIgnoreCase);

    /// <summary>Widget açık değilse ekler, sonra döndürür.</summary>
    private T? Widget<T>(string type) where T : WidgetBase
    {
        if (!_manager.Has(type)) _manager.Add(type);
        _manager.SetHidden(false);
        return _manager.Find<T>();
    }

    private static Command Search(string query) =>
        new("", L.F($"Web'de ara: {query}"), L.T("Tarayıcıda Google araması"),
            () => Start("https://www.google.com/search?q=" + Uri.EscapeDataString(query)));

    private static bool Start(string file, string arguments = "")
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("Komut çalıştırılamadı", ex);
            return false;
        }
    }

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();
}

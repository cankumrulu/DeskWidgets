// Dosyalara dokunan tek parça olan DesktopTidier'ın testleri. Paket gerektirmez:
//   dotnet run --project tests/DeskWidgets.Tests
// Her test kendi geçici klasöründe çalışır; gerçek masaüstüne dokunulmaz.
using DeskWidgets.Core;
using DeskWidgets.Tools;

int failed = 0;
if (args is ["--demo", var demoLanguage, var demoFolder])
{
    DemoRender.Run(demoLanguage, demoFolder);
    return 0;
}
if (args.Contains("--window-live"))
{
    System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);
    return WindowArrangerTests.Live();
}
if (args.Contains("--peripheral-ui"))
{
    PeripheralWindowTest.Run();
    return 0;
}
if (args.Contains("--peripheral-check"))
{
    foreach (var d in await DeviceBattery.ReadAsync()) Console.WriteLine($"{d.Source} {d.Name} {d.Label}");
    var report=await HidBattery.Diagnostics();
    Console.WriteLine($"HID: {report.Split(Environment.NewLine).Length}");
    Console.WriteLine(string.Join(Environment.NewLine,report.Split(Environment.NewLine).Where(line=>line.Contains("1532"))));
    if (report.Contains('#') || report.Contains((char)92)) throw new Exception("Device path exposed");
    return 0;
}
if (args.Contains("--component-memory"))
{
    ComponentMemory.Run();
    return 0;
}
if (args.Contains("--sensor-memory"))
{
    var exe = Path.GetFullPath(args[Array.IndexOf(args, "--sensor-memory") + 1]);
    using var host = new DeskWidgets.Widgets.SystemMonitor.GpuSensorHost(exe);
    int? SensorId() => (typeof(DeskWidgets.Widgets.SystemMonitor.GpuSensorHost)
        .GetField("_child", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
        .GetValue(host) as System.Diagnostics.Process)?.Id;
    var initial = host.Read() ?? throw new Exception("No NVIDIA sensor");
    using var sensor = System.Diagnostics.Process.GetProcessById(SensorId()!.Value);
    host.ReleaseIdle();
    if (sensor.HasExited) throw new Exception("Released active sensor");
    await Task.Delay(15500);
    host.ReleaseIdle();
    if (!sensor.WaitForExit(3000)) throw new Exception("Idle sensor process still running");
    var again = host.Read();
    if (again == null || again.MemoryTotal != initial.MemoryTotal) throw new Exception("Sensor resume");
    Console.WriteLine("Sensor resume OK");
    return 0;
}
if (args.Contains("--process-memory"))
{
    var list = new ProcessList();
    var monitor = new DeskWidgets.Widgets.SystemMonitor.SystemStats();
    void Benchmark(string label, Action read)
    {
        read();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        long initial = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++) read();
        Console.WriteLine($"{label} {(GC.GetAllocatedBytesForCurrentThread()-initial)/10} bytes/read {timer.Elapsed.TotalMilliseconds/10:F1} ms");
    }
    Benchmark("Programs", () => list.Read());
    Benchmark("Monitor", () => monitor.ReadTopProcesses(5));
    foreach (var group in list.Read().Where(g => g.Exe.EndsWith("msedgewebview2.exe", StringComparison.OrdinalIgnoreCase)))
        Console.WriteLine($"{group.Name} {group.Count} {group.Memory/1048576} MiB {group.Hosts}");
    Console.WriteLine($"Private {list.PrivateMemory} Self {list.OwnMemory/1048576} MiB");
    ProcessPanelTests.Run();
    return 0;
}
if (args is ["--wallpaper-player", var clipPath])
{
    WallpaperPlayerTests.Run(clipPath);
    return 0;
}
if(args.Contains("--import-fixtures") || args.Contains("--import-live"))
{
    await WallpaperImportTests.Run(args.Contains("--import-live"));
    return 0;
}
if (args.Contains("--gallery"))
{
    GalleryTests.Run();
    return 0;
}

if (args.Contains("--awake-native"))
{
    KeepAwakeTests.Native(args[Array.IndexOf(args, "--awake-native") + 1]);
    return 0;
}
if (args.Contains("--awake-owner"))
{
    KeepAwakeTests.Owner(args[Array.IndexOf(args, "--awake-owner") + 1]);
    return 0;
}
if (args.Contains("--download-link-ui"))
{
    DownloadLinkUiTests.Run(args.SkipWhile(arg => arg != "--download-link-ui").Skip(1).FirstOrDefault() ?? "tr");
    return 0;
}

if (args.Contains("--workspace-ui"))
{
    var options = args.SkipWhile(arg => arg != "--workspace-ui").Skip(1).ToArray();
    WorkspaceUiTests.Run(options.FirstOrDefault() ?? "tr", options.Skip(1).FirstOrDefault());
    return 0;
}
if (args.Contains("--workspaces"))
{
    WorkspaceTests.Run(Verify);
    return failed == 0 ? 0 : 1;
}

if (args.Contains("--language-ui"))
{
    var options = args.SkipWhile(arg => arg != "--language-ui").Skip(1).ToArray();
    LocalizationUiTests.Run(options.FirstOrDefault() ?? "en", options.Skip(1).FirstOrDefault());
    return 0;
}

if (args.Contains("--clipboard-ui"))
{
    ClipboardHistoryUiTests.Run(args.SkipWhile(arg => arg != "--clipboard-ui").Skip(1).FirstOrDefault());
    return 0;
}

if (args.Contains("--office"))
    return OfficeConvertCheck.Run(args.SkipWhile(arg => arg != "--office").Skip(1).First());

// Elle denetim: ses çıkışlarını listeler, zaten varsayılan olanı yeniden seçer (bir şey değişmez).
if (args.Contains("--audio-outputs"))
{
    var outputs = DeskWidgets.Tools.AudioOutputs.List();
    foreach (var output in outputs) Console.WriteLine($"{(output.Current ? "*" : " ")} {output.Name}");
    var current = outputs.FirstOrDefault(o => o.Current);
    Console.WriteLine(current is not null && DeskWidgets.Tools.AudioOutputs.SetDefault(current.Id) ? "GEÇTİ varsayılan ayarlanabiliyor" : "KALDI");
    return 0;
}

// Elle denetim: klasördeki bir ses dosyasını çevirir ve klasörü sıkıştırır (ffmpeg gerekir).
if (args.Contains("--media"))
{
    var folder = args.SkipWhile(arg => arg != "--media").Skip(1).First();
    var wav = Directory.GetFiles(folder, "*.wav").First();
    foreach (var format in new[] { "mp3", "m4a" })
        Console.WriteLine(DeskWidgets.Tools.MediaConverter.ToAudioAsync(wav, format).Result is { } made ? $"GEÇTİ {Path.GetFileName(made)} ({new FileInfo(made).Length} bayt)" : $"KALDI {format}");
    var zip = DeskWidgets.Tools.MediaConverter.Zip(new[] { wav, folder });
    Console.WriteLine(zip is null ? "KALDI zip" : $"GEÇTİ {Path.GetFileName(zip)}: {System.IO.Compression.ZipFile.OpenRead(zip).Entries.Count} giriş");
    return 0;
}

if (args.Contains("--start-ui"))
{
    StartDesignTests.Run(args.SkipWhile(arg => arg != "--start-ui").Skip(1).First());
    return 0;
}

if (args.Contains("--control-ui"))
{
    ControlCenterUiTests.Run(args.SkipWhile(arg => arg != "--control-ui").Skip(1).FirstOrDefault());
    return 0;
}
if (args.Contains("--widgets-ui"))
{
    WidgetDesignTests.Run(args.SkipWhile(arg => arg != "--widgets-ui").Skip(1).First());
    return 0;
}

if (args.Contains("--topbar-ui"))
{
    TopBarOverflowUiTests.Run(args.SkipWhile(arg => arg != "--topbar-ui").Skip(1).FirstOrDefault());
    return 0;
}

if (args.Contains("--commands-ui"))
{
    CommandLibraryUiTests.Run(args.SkipWhile(arg => arg != "--commands-ui").Skip(1).FirstOrDefault());
    return 0;
}

if (args.Contains("--dock-behavior-ui"))
{
    DockBehaviorUiTests.Run(args.SkipWhile(arg => arg != "--dock-behavior-ui").Skip(1).FirstOrDefault());
    return 0;
}

if (args.Contains("--backup-local"))
{
    SettingsBackupTests.CheckLocal();
    return 0;
}

if (args.Contains("--backup-ui"))
{
    SettingsBackupUiTests.Run(args.SkipWhile(arg => arg != "--backup-ui").Skip(1).FirstOrDefault());
    return 0;
}
if (args.Contains("--backup"))
{
    SettingsBackupTests.Run(Verify);
    return failed == 0 ? 0 : 1;
}

if (args.Contains("--usage-ui"))
{
    UsageUiTests.Run();
    return 0;
}

if (args is ["--dock-lifetime-child"])
{
    Console.WriteLine("ready");
    Thread.Sleep(Timeout.Infinite);
    return 0;
}

if (args.Contains("--onboarding-ui"))
{
    OnboardingTests.RunWindows(args.SkipWhile(arg => arg != "--onboarding-ui").Skip(1).FirstOrDefault());
    return 0;
}
if (args.Contains("--display-ui"))
{
    DisplayLayoutTests.RunWindows();
    return 0;
}
if (args.Contains("--shelf-transfer"))
{
    ShelfTransferTests.Run(Verify);
    return failed == 0 ? 0 : 1;
}
if (args.Contains("--shelf-ui"))
{
    ShelfTransferUiTests.Run(args.SkipWhile(arg => arg != "--shelf-ui").Skip(1).FirstOrDefault());
    return 0;
}

OnboardingTests.RunState(Verify);
ShortcutTests.Run(Verify);
WindowArrangerTests.Run(Verify);
{
    // "+" çalıyor demek.
    string? Media(string? shown, string? current, bool spotifyFirst, params string[] sessions)
    {
        string? Find(string? name) => sessions.FirstOrDefault(s => s.TrimEnd('+') == name);
        return DeskWidgets.Widgets.NowPlaying.MediaService.Pick(sessions, Find(shown), Find(current), s => s.EndsWith('+'),
            s => spotifyFirst && s.StartsWith("spotify"), (a, b) => a.TrimEnd('+') == b.TrimEnd('+'))?.TrimEnd('+');
    }
    Verify("İlk çalan gösterimde kalır", Media("opera", "spotify", true, "spotify+", "opera+") == "opera");
    Verify("Duraklayınca çalan uygulamaya geçilir", Media("opera", "opera", false, "spotify+", "opera") == "spotify"
        && Media("spotify", "spotify", true, "spotify", "opera+") == "opera");
    Verify("Hiçbiri çalmıyorsa gösterilen kalır", Media("opera", "spotify", true, "spotify", "opera") == "opera"
        && Media("opera", "spotify", true, "spotify") == "spotify" && Media(null, null, true) == null);
}
DockAppTests.Run(Verify);
PeripheralTests.Run(Verify);
DockBehaviorTests.Run(Verify);
DisplayLayoutTests.Run(Verify);
ShelfTransferTests.Run(Verify);
UsageTests.Run(Verify);
SettingsBackupTests.Run(Verify);
CommandLibraryTests.Run(Verify);
StartSearchTests.Run(Verify);
TopBarOverflowTests.Run(Verify);
{
    const string fullLink="https://www.youtube.com/shorts/Abc123?si=test&list=items";
    Verify("İndirici bırakılan bağlantıyı eksiksiz korur", TopBarWindow.DroppedAddress(fullLink)==fullLink);
    Verify("İndirici geçersiz bırakmayı reddeder", new[]{"file:///a.mp4","https://www.youtube.com/","https://a.com/\nhttps://b.com/","javascript:alert(1)","https://a:b@example.com"}.All(s=>TopBarWindow.DroppedAddress(s)==null));
    double wheel=0;
    Verify("Hassas tekerlek ve çoklu adım",TopBarWindow.WheelChange(30,true,ref wheel)==0 && TopBarWindow.WheelChange(90,true,ref wheel)==.01 && TopBarWindow.WheelChange(-240,false,ref wheel)==-.08);
    Verify("Pil tahmini yalnızca geçerli veride", TopBarWindow.BatteryEstimate(false,5400).Contains(ScreenTime.Format(5400)) && TopBarWindow.BatteryEstimate(true,5400)!=TopBarWindow.BatteryEstimate(false,5400) && !TopBarWindow.BatteryEstimate(false,-1).Contains("-1"));
    var editor = new AppSettings { HiddenBarItems = ["media","title"] };
    PanelWindow.SelectBarProfile(editor,"minimal");
    PanelWindow.SelectBarProfile(editor,"developer");
    Verify("Geliştirici profili limitleri gösterir", !editor.HiddenBarItems.Contains("codex") && !editor.HiddenBarItems.Contains("claude"));
    PanelWindow.SelectBarProfile(editor,"");
    Verify("Özel görünüm kaybolmaz", editor.HiddenBarItems.SequenceEqual(new[]{"media","title"}));
    editor.BarOrder=PanelWindow.MoveBarItem(editor,"clock","media",false);
    Verify("Saat sola taşınır",TopBarWindow.Groups(editor).First().Last()=="clock");
    Verify("Öncelikli öğe korunur",TopBarOverflowPolicy.Fit(80,0,[new("clock",60),new("title",60)],10,["title"]).Contains("clock"));
    var ordered = new AppSettings { BarOrder = ["clock","download","tools","clock","missing"] };
    var sections = TopBarWindow.Groups(ordered).ToArray();
    Verify("Kapsüller: sırayı koru, bilinmeyen ve yinelenen anahtarları at",
        sections[0].Take(2).SequenceEqual(new[]{"download","tools"}) && sections[1].Single()=="media" &&
        sections[2].First()=="clock" && sections.SelectMany(x=>x).Order().SequenceEqual(TopBarWindow.Items.Select(i=>i.Key).Order()));
    var icon = System.Windows.Media.Imaging.BitmapSource.Create(2,1,96,96,System.Windows.Media.PixelFormats.Bgra32,
        null,new byte[]{0,190,20,255,0,0,255,0},8);
    Verify("Dock: saydam piksel ışık rengini etkilemez", Glass.IconColor(icon) is { G: > 220, R: < 80, B: < 80 });
}
ClipboardHistoryTests.Run(Verify);
LocalizationTests.Run(Verify);
AdaptiveThemeTests.Run(Verify);
WidgetLayoutTests.Run(Verify);
WorkspaceTests.Run(Verify);
VideoLinkTests.Run(Verify);
KeepAwakeTests.Run(Verify);
var logos = new[] { @"a\L.targetsize-16_altform-unplated.png", @"a\L.targetsize-256_altform-unplated.png", @"a\L.targetsize-48_altform-unplated.png",
    @"a\L.targetsize-256_altform-unplated_contrast-black.png", @"a\L.targetsize-256_altform-lightunplated.png", @"a\L.scale-200.png" };
Verify("Simge: zeminsiz olanlardan büyüğü, açık temada açık tema çizimi seçilir",
    DeskWidgets.Docking.ShellIcon.PickUnplated(logos, false) == logos[1] && DeskWidgets.Docking.ShellIcon.PickUnplated(logos, true) == logos[4] &&
    DeskWidgets.Docking.ShellIcon.PickUnplated(logos.Take(1).ToList(), false) is null, "");
{
    // Gerçek bir mağaza uygulamasında (Ayarlar) paket içindeki resim okunabiliyor mu.
    System.Windows.Media.Imaging.BitmapSource? flat = null;
    var thread = new Thread(() => flat = DeskWidgets.Docking.ShellIcon.Unplated(@"shell:AppsFolder\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel"));
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    Verify("Simge: Ayarlar'ın zeminsiz resmi okunur", flat is { PixelWidth: >= 100 }, "");
    if (flat is not null && Environment.GetEnvironmentVariable("DW_ICON_OUT") is { Length: > 0 } output)
    {
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(flat));
        using var stream = File.Create(output);
        png.Save(stream);
    }
}
var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
Verify("Dock: kimlik bildirmeyen Gezgin penceresi sabitlenen Gezgin'le eşleşir",
    DeskWidgets.Docking.RunningApps.Key(null, explorer) == "Microsoft.Windows.Explorer" &&
    DeskWidgets.Docking.RunningApps.Key("Microsoft.Windows.ControlPanel", explorer) == "Microsoft.Windows.ControlPanel" &&
    DeskWidgets.Docking.RunningApps.Key(null, @"C:\a\b.exe") == @"C:\a\b.exe", "");
Verify("İşlemci sıcaklığı: boş ve sabit bölgeler elenir",
    DeskWidgets.Widgets.SystemMonitor.CpuTemperature.Pick(new double[] { 0, 2932, 3442 }) is > 71 and < 71.2 &&
    DeskWidgets.Widgets.SystemMonitor.CpuTemperature.Pick(new double[] { 0, 2932 }) is null, "");

Test("Dosyalar türüne göre klasörlenir", (root, tidier) =>
{
    Write(root, "a.jpg", "b.pdf", "c.mp3", "d.zip", "e.xyz");
    Tidy(tidier);
    Expect(root, "Arşivler/d.zip", "Belgeler/b.pdf", "Diğer/e.xyz", "Müzik/c.mp3", "Resimler/a.jpg");
});

Test("Sistem, geçici ve gizli dosyalar ile klasörler yerinde kalır", (root, tidier) =>
{
    Write(root, "k.dll", "~$r.docx", "y.crdownload", "gizli.txt", "Projem/kod.cs");
    File.SetAttributes(Path.Combine(root, "gizli.txt"), FileAttributes.Hidden);
    Check(tidier.Plan(includeShortcuts: true).Count == 0, "toplanacak dosya bulunmamalıydı");
});

Test("Toplananlar klasörü: yeni klasör açılır, eski adlar yeniden kullanılır", (root, _) =>
{
    var tidier = new DesktopTidier(root, Path.Combine(root, "..", "undo2.json"));
    Write(root, "a.jpg", "k.cs", "x.zip", "_Toplananlar/Kodlar/eski.cs", "_Toplananlar/Diger/e.bin", "z.xyz");
    var moves = Tidy(tidier);
    Expect(root, "_Toplananlar/Arşivler/x.zip", "_Toplananlar/Diger/e.bin", "_Toplananlar/Diger/z.xyz", "_Toplananlar/Kodlar/eski.cs", "_Toplananlar/Kodlar/k.cs", "_Toplananlar/Resimler/a.jpg");
    Check(!Directory.Exists(Path.Combine(root, "Resimler")), "masaüstüne kategori klasörü açıldı");
});

Test("Kısayollar yalnızca istenirse toplanır", (root, tidier) =>
{
    Write(root, "oyun.lnk", "site.url");
    Check(tidier.Plan(includeShortcuts: false).Count == 0, "kısayol istenmeden seçildi");
    Check(tidier.Plan(includeShortcuts: true).Count == 2, "kısayollar seçilmedi");
});

Test("Var olan dosyanın üstüne yazılmaz", (root, tidier) =>
{
    Write(root, "Resimler/a.jpg");
    File.WriteAllText(Path.Combine(root, "a.jpg"), "yeni");
    Tidy(tidier);
    Expect(root, "Resimler/a (2).jpg", "Resimler/a.jpg");
    Check(File.ReadAllText(Path.Combine(root, "Resimler", "a.jpg")) == "Resimler/a.jpg", "eski dosyanın içeriği değişti");
});

Test("Açık dosya yerinde kalır, diğerleri toplanır", (root, tidier) =>
{
    Write(root, "acik.pdf", "b.txt");
    using (new FileStream(Path.Combine(root, "acik.pdf"), FileMode.Open, FileAccess.Read, FileShare.None))
        Check(Tidy(tidier).Count == 1, "yalnızca bir dosya taşınmalıydı");
    Expect(root, "acik.pdf", "Belgeler/b.txt");
});

Test("Geri alma her şeyi eski yerine koyar, var olan klasörleri bırakır", (root, tidier) =>
{
    Write(root, "a.jpg", "b.pdf", "Resimler/eski.png");
    Tidy(tidier);
    Check(tidier.Undo() == 2, "iki dosya geri gelmeliydi");
    Expect(root, "Resimler/eski.png", "a.jpg", "b.pdf");
    Check(!Directory.Exists(Path.Combine(root, "Belgeler")), "boşalan klasör kaldırılmadı");
    Check(!tidier.CanUndo, "ikinci kez geri alınabiliyor");
});

Test("Geri alırken aynı adda yeni dosya varsa ikisi de korunur", (root, tidier) =>
{
    Write(root, "b.txt");
    Tidy(tidier);
    File.WriteAllText(Path.Combine(root, "b.txt"), "sonradan");
    tidier.Undo();
    Check(File.ReadAllText(Path.Combine(root, "b.txt")) == "sonradan", "yeni dosyanın üstüne yazıldı");
    Check(Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length == 2, "dosya kayboldu");
});

// Hatırlatıcı cümlelerini çözümleme. Sabit bir "şimdi" kullanılır: Perşembe 17 Aralık 2026, 10:00.
var now = new DateTime(2026, 12, 17, 10, 0, 0);

void Parse(string name, string text, DateTime? when, string? message, DateTime? selected = null)
{
    var result = DeskWidgets.Core.CommandEngine.ParseDated(text, now, selected);
    Console.WriteLine(Matches(result, when, message) ? $"GEÇTİ  {name}" : $"KALDI  {name}: '{text}' -> {result?.When:g} / {result?.Message}");
    if (!Matches(result, when, message)) failed++;
}

static bool Matches((DateTime When, string Message)? result, DateTime? when, string? message) =>
    when is null ? result is null : result is { } r && r.When == when && r.Message == message;

// Dosya arama: ad eşleştirme.
var files = new[]
{
    new FileEntry("Sınav notları.pdf", @"C:\b\Sınav notları.pdf", false, new DateTime(2026, 1, 1)),
    new FileEntry("Rapor.docx", @"C:\b\Rapor.docx", false, new DateTime(2026, 5, 1)),
    new FileEntry("Yıllık rapor 2025.xlsx", @"C:\b\Yıllık rapor 2025.xlsx", false, new DateTime(2026, 6, 1)),
    new FileEntry("İşler", @"C:\b\İşler", true, new DateTime(2026, 2, 1)),
};
void Find(string name, string query, params string[] expected)
{
    var got = DeskWidgets.Core.FileIndex.Search(files, query, 5).Select(f => f.Name).ToArray();
    var ok = got.SequenceEqual(expected);
    Console.WriteLine(ok ? $"GEÇTİ  {name}" : $"KALDI  {name}: '{query}' -> [{string.Join(", ", got)}]");
    if (!ok) failed++;
}
Find("Aksansız yazılan Türkçe ad bulunur", "sinav", "Sınav notları.pdf");
Find("Büyük İ ve ı karışmaz", "isler", "İşler");
Find("Ada başlayan önde, sonra yeni olan", "rapor", "Rapor.docx", "Yıllık rapor 2025.xlsx");
Find("Kelime sırası önemsiz", "2025 rapor", "Yıllık rapor 2025.xlsx");
Find("Eşleşmeyen boş döner", "yok böyle", new string[0]);
{
    var catalog = new FileIndex.Catalog();
    var masks = new FileIndex.Catalog();
    int rootId = masks.Folder(@"C:\test");
    foreach (int length in new[] { 1, 7, 8, 9, 63, 127, 255, 256, 257 })
    {
        string mixed = new string('z', length - 1) + "A";
        masks.Add(rootId, mixed, false, DateTime.Today);
        Verify($"Dizin: harf maskesi {length}", masks[masks.Count - 1].Name == mixed);
    }
    var sharedBrush = ThemeService.Brush("#123456");
    Verify("Tema: dondurulan renk paylaşılır", sharedBrush.IsFrozen && ReferenceEquals(sharedBrush, ThemeService.Brush("#123456")));
    var parent = catalog.Folder(@"C:\b");
    foreach (var item in files) catalog.Add(parent, item.Name, item.IsFolder, item.Modified);
    for (int i = 0; i < 5000; i++)
        catalog.Add(parent, $"DOSYA {i:D4} " + new string('x', i % 49), i % 7 == 0, new DateTime(2026, 1, 1).AddHours(i % 17));
    catalog.Add(3, "İç klasör", true, DateTime.Today);
    catalog.Add(5004, "ödev.txt", false, DateTime.Today);
    catalog.Add(5004, "📁 東京 " + new string('ş', 30), false, DateTime.Today);
    Verify("Dizin: iç içe klasör yolu", catalog[5005].Path == @"C:\b\İşler\İç klasör\ödev.txt");
    var reference = catalog.ToArray();
    var packedIndex = new FileIndex.Catalog(true);
    int packedRoot = packedIndex.Folder(@"C:\b");
    for (int i = 0; i < reference.Length; i++)
    {
        var f = reference[i];
        packedIndex.Add(i == 5004 ? 3 : i >= 5005 ? 5004 : packedRoot, f.Name, f.IsFolder, f.Modified);
    }
    packedIndex.Finish();
    packedIndex.Expand();
    Verify("Dizin: sıkıştırma sonrası ad, yol, tarih ve tür korunur",
        packedIndex.Zip(reference).All(p => p.First.Path == p.Second.Path && p.First.Modified == p.Second.Modified &&
            p.First.IsFolder == p.Second.IsFolder) && packedIndex.Count == reference.Length);
    Verify("Dizin: açılan sayfalarda Türkçe arama", FileIndex.Search(packedIndex, "odev", 3).First().Path == reference[5005].Path);
    Verify("Dizin: UTF-8 çok baytlı ad", catalog[5006].Name == "📁 東京 " + new string('ş', 30));
    Verify("Dizin: blok sınırı, klasör ve tarih", catalog.Count == 5007 && catalog[2055].IsFolder &&
        catalog[2055].Path == Path.Join(@"C:\b", "DOSYA 2051 " + new string('x', 2051 % 49)) &&
        catalog[2055].Modified == new DateTime(2026, 1, 1).AddHours(2051 % 17));
    foreach (var term in new[] { "isler", "sinav", "rapor", "dosya", "x dosya", "0", "  ", "東京", "📁 sss" })
        Verify("Dizin: sıralama ve eşleşme " + term, new[] { 0, 1, 3, 8, 100 }.All(limit =>
            FileIndex.Search(catalog, term, limit).Select(f => f.Path)
                .SequenceEqual(FileIndex.Search(reference, term, limit).Select(f => f.Path))));
}
{
    byte[] pixels = [0, 0, 0, 0, 70, 40, 100, 130, 210, 24, 64, 255];
    var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(3, 1, 96, 96,
        System.Windows.Media.PixelFormats.Pbgra32, null, pixels, 12);
    var restored = DeskWidgets.Docking.ShellIcon.PackedIcon.Pack(bitmap).Unpack();
    var copy = new byte[12];
    restored.CopyPixels(copy, 12, 0);
    Verify("Simge: önbellekte renk ve saydamlık kayıpsız", restored.IsFrozen && pixels.SequenceEqual(copy));
}

// Claude kullanım hesabı.
void Verify(string name, bool ok, string detail = "")
{
    Console.WriteLine(ok ? $"GEÇTİ  {name}" : $"KALDI  {name} {detail}");
    if (!ok) failed++;
}
UsageEntry Use(string utc, long output, string key, long input = 10, long write = 0, long read = 0) =>
    new(DateTime.SpecifyKind(DateTime.Parse(utc, null, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal), DateTimeKind.Utc), key, input, output, write, read);
var usageNow = DateTime.SpecifyKind(new DateTime(2026, 12, 17, 13, 0, 0), DateTimeKind.Local);
var utcNow = usageNow.ToUniversalTime();
string At(double hoursAgo) => utcNow.AddHours(-hoursAgo).ToString("o");

var sampleLine = "{\"type\":\"assistant\",\"timestamp\":\"2026-12-17T10:20:00.000Z\",\"requestId\":\"r1\",\"message\":{\"id\":\"m1\",\"model\":\"claude-sonnet-5-5\",\"usage\":{\"input_tokens\":2,\"cache_creation_input_tokens\":100,\"cache_read_input_tokens\":5000,\"output_tokens\":30}}}";
var parsed = ClaudeUsage.ParseLine(sampleLine);
Verify("Kayıt satırı çözülür", parsed is { Input: 2, Output: 30, CacheWrite: 100, CacheRead: 5000, Key: "m1:r1" } && parsed.Work == 132, parsed?.ToString() ?? "null");
Verify("Yapay (synthetic) satır sayılmaz", ClaudeUsage.ParseLine(sampleLine.Replace("claude-sonnet-5-5", "<synthetic>")) is null);
Verify("Kullanımsız ve bozuk satır sayılmaz", ClaudeUsage.ParseLine("{\"type\":\"user\"}") is null && ClaudeUsage.ParseLine("{bozuk") is null);

var one = ClaudeUsage.Summarize(new[] { Use(At(1.5), 100, "a"), Use(At(0.5), 50, "b") }, usageNow);
Verify("Etkin oturum toplanır", one.Session is { Messages: 2 } s1 && s1.Work == 110 + 60, one.Session?.ToString() ?? "null");
var gap = ClaudeUsage.Summarize(new[] { Use(At(9), 100, "a"), Use(At(0.5), 50, "b") }, usageNow);
Verify("5 saatten eski blok oturum sayılmaz, yenisi başlar", gap.Session is { Messages: 1 } s2 && s2.Work == 60, gap.Session?.ToString() ?? "null");
var over = ClaudeUsage.Summarize(new[] { Use(At(6), 100, "a") }, usageNow);
Verify("Süresi dolmuş oturum yok", over.Session is null);
Verify("Hafta toplamı 7 günü kapsar", ClaudeUsage.Summarize(new[] { Use(At(24 * 6), 100, "a"), Use(At(24 * 8), 900, "b"), Use(At(1), 40, "c") }, usageNow).WeekWork == 110 + 50);
var limitNow = new DateTime(2026, 12, 17, 12, 0, 0);
long Epoch(DateTime t) => new DateTimeOffset(t).ToUnixTimeSeconds();
var limitJson = "{\"rate_limits\":{\"five_hour\":{\"used_percentage\":21.4,\"resets_at\":" + Epoch(limitNow.AddHours(2)) + "},\"seven_day\":{\"used_percentage\":20,\"resets_at\":" + Epoch(limitNow.AddDays(1)) + "}}}";
var limits = RateLimits.Parse(limitJson, limitNow, limitNow);
Verify("Gerçek limitler çözülür", limits is { Session.Percent: > 21.3 and < 21.5, Week.Percent: 20 } && limits.Session!.Resets == limitNow.AddHours(2));
Verify("Süresi dolan pencere düşer", RateLimits.Parse(limitJson, limitNow.AddHours(3), limitNow) is { Session: null, Week: not null });
Verify("Limitsiz ya da bozuk girdi null", RateLimits.Parse("{\"model\":1}", limitNow, limitNow) is null && RateLimits.Parse("{x", limitNow, limitNow) is null);
var manualNow = new DateTime(2026, 12, 18, 15, 30, 0);
Verify("Elle giriş: bugün kalan saat", UsageService.ParseManual("21 19:40", manualNow) is { Percent: 21 } m1 && m1.Resets == new DateTime(2026, 12, 18, 19, 40, 0));
Verify("Elle giriş: geçmiş saat yarına kayar", UsageService.ParseManual("%5, 08:00", manualNow) is { } m2 && m2.Resets == new DateTime(2026, 12, 19, 8, 0, 0));
Verify("Elle giriş: gün farkı", UsageService.ParseManual("20 20:00 +3", manualNow) is { } m3 && m3.Resets == new DateTime(2026, 12, 21, 20, 0, 0));
Verify("Elle giriş: geçersiz", UsageService.ParseManual("150 10:00", manualNow) is null && UsageService.ParseManual("abc", manualNow) is null);
Verify("Öneri: Flow Launcher ve TranslucentTB gereksiz sayılır", ProcessList.SuggestionFor(@"C:\Users\x\AppData\Local\FlowLauncher\app-2.1.4\Flow.Launcher.exe") is not null && ProcessList.SuggestionFor(@"C:\Program Files\WindowsApps\TranslucentTB.exe") is not null);
Verify("Öneri: tarayıcı, Spotify ve Wallpaper Engine önerilmez", ProcessList.SuggestionFor(@"C:\Opera\opera.exe") is null && ProcessList.SuggestionFor(@"C:\x\Spotify.exe") is null && ProcessList.SuggestionFor(@"C:\x\wallpaper64.exe") is null);
{
    var kept = new List<string>();
    ProcessList.Keep(kept, @"C:\x\app-1.0\Flow.Launcher.exe", true);
    ProcessList.Keep(kept, @"C:\x\app-1.0\Flow.Launcher.exe", true);
    var remembered = kept.Count == 1 && ProcessList.IsKept(kept, @"C:\x\app-2.0\flow.launcher.exe");
    ProcessList.Keep(kept, @"C:\x\app-2.0\Flow.Launcher.exe", false);
    Verify("Optimize: kaldırılan işaret sürüm değişse de hatırlanır, geri konabilir", remembered && kept.Count == 0);
}
Verify("Öneri: yeni programlar ve kendi kuralın", ProcessList.SuggestionFor(@"C:\x\PowerToys.PowerLauncher.exe") is not null && ProcessList.SuggestionFor(@"C:\x\Lively.exe") is not null
    && ProcessList.SuggestionFor(@"C:\x\benim.exe") is null && ProcessList.SuggestionFor(@"C:\y\Benim.exe", new List<string> { "benim.exe" }) is not null);
Verify("Geri al: açılış bağımsız değişkenleri korunur", OptimizeUndo.Arguments("\"C:\\P F\\x.exe\" --tray /s") == "--tray /s" && OptimizeUndo.Arguments(@"C:\x\y.exe -hidden") == "-hidden" && OptimizeUndo.Arguments(@"C:\x\y.exe") == "");
{
    var root = Path.Combine(Path.GetTempPath(), "dw-store-" + Guid.NewGuid().ToString("N"));
    var package = Path.Combine(root, "WindowsApps", "Ornek.Uygulama_1.2.0.0_x64__abc123");
    Directory.CreateDirectory(package);
    File.WriteAllText(Path.Combine(package, "AppxManifest.xml"), "<Package xmlns=\"urn:x\"><Applications><Application Id=\"Yardimci\" Executable=\"y.exe\"/><Application Id=\"App\" Executable=\"app\\x.exe\"/></Applications></Package>");
    Verify("Geri al: mağaza uygulaması kimliğiyle açılır", OptimizeUndo.StoreId(Path.Combine(package, "app", "x.exe")) == "Ornek.Uygulama_abc123!App" && OptimizeUndo.StoreId(@"C:\x\y.exe") is null);
    Directory.Delete(root, true);
}
{
    var today = DateTime.Now;
    var history = new List<OptimizeRecord> { new(today.AddDays(-9), 5, 900) };
    OptimizeUndo.Record(history, new OptimizeRecord(today.AddDays(-2), 2, 100));
    OptimizeUndo.Record(history, new OptimizeRecord(today, 3, 50));
    Verify("Optimize: haftalık özet yalnızca son 7 günü toplar", history.Count == 2 && OptimizeUndo.Week(history, today) == (2, 5, 150));
    Verify("Optimize: ölçüm eksiye düşmez, kapatılanı aşmaz", OptimizeUndo.Measured(500, 600, 80) == 0 && OptimizeUndo.Measured(900, 100, 80) == 80 && OptimizeUndo.Measured(900, 870, 80) == 30);
}
{
    var alerts = new MemoryAlerts();
    var big = new ProcessGroup("Büyük", @"C:\x\buyuk.exe", 1, 300, 0, false, new[] { 1 });
    var list = new List<ProcessGroup> { big };
    var none = new List<string>();
    var at = DateTime.Now;
    var first = alerts.Check(list, 200, none, null, at);
    var second = alerts.Check(list, 200, none, null, at.AddSeconds(30));
    var soon = alerts.Check(list, 200, none, null, at.AddMinutes(10));
    var later = alerts.Check(list, 200, none, null, at.AddHours(2));
    Verify("Bellek uyarısı: iki ölçümde bir kez sorar, bir saat susar", first is null && second == big && soon is null && later == big);
    Verify("Bellek uyarısı: sorulmayan, öndeki ve sınır altı program sorulmaz",
        alerts.Check(list, 200, new List<string> { "BUYUK.exe" }, null, at.AddHours(5)) is null
        && alerts.Check(list, 200, none, @"C:\x\buyuk.exe", at.AddHours(6)) is null
        && alerts.Check(list, 400, none, null, at.AddHours(7)) is null);
}
{
    var map = new Dictionary<int, (int Parent, string Name)> { [1] = (0, "explorer.exe"), [10] = (1, "a.exe"), [11] = (10, "a.exe"), [12] = (11, "yardimci.exe"), [13] = (99, "a.exe") };
    var tree = ProcessTree.Build(new[] { 10, 11, 13 }, map);
    Verify("Süreç ağacı: alt süreçler girintili, başka programdan olan da altında", string.Join(" ", tree.Select(n => $"{n.Id}:{n.Depth}")) == "10:0 11:1 12:2 13:0");
    Verify("Süreç ağacı: numarası yeniden kullanılan baba sayılmaz", ProcessTree.Build(new[] { 10, 11 }, map, (_, _) => false).All(n => n.Depth == 0));
    var hosts = new Dictionary<int, ProcessSample>
    {
        [1] = new(1, 0, 1, "SearchHost", 1, default, 1),
        [2] = new(2, 1, 1, "msedgewebview2", 2, default, 1 << 20),
        [3] = new(3, 2, 1, "msedgewebview2", 3, default, 2 << 20),
        [4] = new(4, 0, 1, "TeamViewer", 4, default, 1),
        [5] = new(5, 4, 1, "msedgewebview2", 5, default, 4 << 20)
    };
    var breakdown = ProcessList.Hosts("msedgewebview2.exe", new[] {2,3,5}, hosts);
    Verify("WebView2: ayrı ana uygulamalara göre RAM", breakdown == $"TeamViewer {ProcessList.Size(4<<20)} · SearchHost {ProcessList.Size(3<<20)}");
    hosts[1] = hosts[1] with { Started = 9 };
    Verify("WebView2: yeniden kullanılan süreç kimliği", ProcessSnapshot.WebViewOwner(3,hosts) == null);
    hosts[2] = hosts[2] with { Parent = 2 };
    Verify("WebView2: döngüsel süreç ağacı", ProcessSnapshot.WebViewOwner(2,hosts) == null);
    var live = ProcessTree.Snapshot();
    Verify("Süreç ağacı: canlı okuma bu süreci ve başlatanını verir", live.TryGetValue(Environment.ProcessId, out var me) && me.Parent > 0 && me.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
}
{
    var before = ProcessIo.Bytes(Environment.ProcessId);
    var file = Path.GetTempFileName();
    File.WriteAllBytes(file, new byte[2 << 20]);
    Verify("Süreç G/Ç: yazılan bayt sayaca yansır", ProcessIo.Bytes(Environment.ProcessId) - before >= 2 << 20);
    File.Delete(file);
    ProcessGroup G(double io, int c) => new("x", "x.exe", 1, 1, 0, false, new[] { 1 }, io, c);
    Verify("Süreç G/Ç: sessiz programda ek yazı yok, hareketlide var", ProcessList.Activity(G(1024, 0)) == "" && ProcessList.Activity(G(2 << 20, 3)).Contains("3 bağlantı")
        && ProcessList.Activity(G(300 * 1024, 0)) == " · okuma/yazma 300 KB/sn");
    using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    listener.Start();
    using var client = new System.Net.Sockets.TcpClient();
    client.Connect(System.Net.IPAddress.Loopback, ((System.Net.IPEndPoint)listener.LocalEndpoint).Port);
    Verify("Süreç G/Ç: bilgisayarın kendi içindeki bağlantı sayılmaz", !ProcessIo.Connections().ContainsKey(Environment.ProcessId));
    listener.Stop();
}
{
    var goals = new Dictionary<string, int>();
    var warned = new List<string> { "2000-01-01|eski.exe" };
    var when = DateTime.Now;
    var use = new ScreenDay();
    use.Apps[@"C:\x\app-1\Oyun.exe"] = 1000;
    use.Apps[@"C:\x\app-2\oyun.exe"] = 900;
    ScreenGoals.Cycle(goals, @"C:\x\app-1\Oyun.exe");
    var first = ScreenGoals.Crossed(goals, warned, use, when, @"C:\x\app-2\oyun.exe");
    var again = ScreenGoals.Crossed(goals, warned, use, when, @"C:\x\app-2\oyun.exe");
    Verify("Günlük hedef: sürüm klasörleri toplanır, günde bir kez uyarır", first == 1900 && again is null && warned.Count == 1);
    for (int i = 0; i < 5; i++) ScreenGoals.Cycle(goals, "oyun.exe");
    Verify("Günlük hedef: tıkladıkça artar, sonunda kalkar", goals.Count == 0 && ScreenGoals.Crossed(goals, warned, use, when, "oyun.exe") is null);
}
{
    var root = Path.Combine(Path.GetTempPath(), "dw-cevir-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path.Combine(root, "alt"));
    foreach (var (file, age) in new[] { ("eski.png", 3), ("yeni.jpg", 1), ("not.txt", 0), (@"alt\derin.png", 0) })
    {
        File.WriteAllBytes(Path.Combine(root, file), new byte[] { 1 });
        File.SetLastWriteTimeUtc(Path.Combine(root, file), DateTime.UtcNow.AddHours(-age));
    }
    Verify("Çevir: en son resim seçilir (resim olmayan ve alt klasör sayılmaz)", ConvertCommand.Latest(new[] { root, Path.Combine(root, "yok") }) == Path.Combine(root, "yeni.jpg"));
    var single1 = new[] { Path.Combine(root, "yeni.jpg") };
    Verify("Çevir: tür yazdıkça süzülür", ConvertCommand.Options("", single1, 90).Count == 4 && ConvertCommand.Options("p", single1, 90).Count == 2
        && ConvertCommand.Options("png", single1, 90).Single().Title == "PNG'ye çevir: yeni.jpg" && ConvertCommand.Options("küçült 1280", single1, 90).Single().Title.Contains("1280 px")
        && ConvertCommand.Options("png", Array.Empty<string>(), 90).Count == 0 && ConvertCommand.Options("webp", single1, 90).Count == 0);
    Directory.Delete(root, true);
}
{
    var root = Path.Combine(Path.GetTempPath(), "dw-pdf-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    var picture = Path.Combine(root, "resim.png");
    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(
        8, 8, 96, 96, System.Windows.Media.PixelFormats.Bgr24, null, new byte[8 * 8 * 3], 24)));
    using (var s = File.Create(picture)) encoder.Save(s);
    var a = FileConverter.ToPdf(new[] { picture }, "bir iki")!;
    var b = FileConverter.ToPdf(new[] { picture, picture }, "üç dört")!;
    var before = File.ReadAllBytes(a);
    var merged = PdfTools.Merge(new[] { a, b });
    Verify("PDF birleştir: sayfalar toplanır, kaynak değişmez", merged is not null && PdfTools.PageCount(merged) == 3 && before.SequenceEqual(File.ReadAllBytes(a)));
    Verify("PDF birleştir: ikinci kez yeni ad", PdfTools.Merge(new[] { a, b }) is { } merged2 && merged2.EndsWith("Birleştirilmiş (2).pdf"));
    var parts = PdfTools.Split(merged!);
    var pieces = parts is null ? Array.Empty<string>() : Directory.GetFiles(parts);
    Verify("PDF böl: her sayfa ayrı dosya, yeni klasör", pieces.Length == 3 && pieces.All(f => PdfTools.PageCount(f) == 1) && PdfTools.Split(merged!) != parts);
    var broken = Path.Combine(root, "bozuk.pdf");
    File.WriteAllText(broken, "pdf değil");
    int count = Directory.GetFileSystemEntries(root).Length;
    Verify("PDF: bozuk dosyada ve tek sayfada çıktı üretilmez", PdfTools.Merge(new[] { a, broken }) is null && PdfTools.Split(broken) is null
        && PdfTools.Split(a) is null && Directory.GetFileSystemEntries(root).Length == count);
    Directory.Delete(root, true);
}
if (File.Exists(GifConverter.FfmpegPath))
{
    var root = Path.Combine(Path.GetTempPath(), "dw-gif-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    var video = Path.Combine(root, "klip örneği.mp4");
    var make = new System.Diagnostics.ProcessStartInfo(GifConverter.FfmpegPath) { CreateNoWindow = true, UseShellExecute = false };
    foreach (var a in new[] { "-v", "error", "-f", "lavfi", "-i", "testsrc=size=640x360:rate=10:duration=1", video }) make.ArgumentList.Add(a);
    using (var p = System.Diagnostics.Process.Start(make)!) p.WaitForExit();
    var first = GifConverter.ToGifAsync(video).GetAwaiter().GetResult();
    var second = GifConverter.ToGifAsync(video).GetAwaiter().GetResult();
    var head = first is null ? Array.Empty<byte>() : File.ReadAllBytes(first);
    Verify("GIF: videodan 480 px GIF, ikincisi yeni ad alır, geçici dosya kalmaz", head.Length > 10 && head[0] == 'G' && BitConverter.ToUInt16(head, 6) == 480
        && second is not null && second.EndsWith("(2).gif") && Directory.GetFiles(root).Length == 3);
    File.WriteAllText(Path.Combine(root, "bozuk.mp4"), "video değil");
    Verify("GIF: bozuk videoda dosya bırakmaz", GifConverter.ToGifAsync(Path.Combine(root, "bozuk.mp4")).GetAwaiter().GetResult() is null && Directory.GetFiles(root).Length == 4);
    // Tarayıcı motorunun çözemediği eski MPEG-4, tek sayılı ölçüyle.
    var old = Path.Combine(root, "eski kodek.mp4");
    var encode = new System.Diagnostics.ProcessStartInfo(GifConverter.FfmpegPath) { CreateNoWindow = true, UseShellExecute = false };
    foreach (var a in new[] { "-v", "error", "-f", "lavfi", "-i", "testsrc=size=321x241:rate=10:duration=1", "-c:v", "mpeg4", old }) encode.ArgumentList.Add(a);
    using (var p = System.Diagnostics.Process.Start(encode)!) p.WaitForExit();
    var count = Directory.GetFiles(root).Length;
    var h264 = VideoConverter.ToH264Async(old, GifConverter.FfmpegPath).GetAwaiter().GetResult();
    Verify("Duvar kâğıdı: oynamayan video H.264 kopyaya dönüşür, asıl dosya kalır", h264 is not null && h264.EndsWith("eski kodek (H264).mp4")
        && File.ReadAllText(h264, System.Text.Encoding.Latin1).Contains("avc1") && File.Exists(old) && Directory.GetFiles(root).Length == count + 1);
    Verify("Duvar kâğıdı: bozuk videoda dönüştürme dosya bırakmaz", VideoConverter.ToH264Async(Path.Combine(root, "bozuk.mp4"), GifConverter.FfmpegPath).GetAwaiter().GetResult() is null
        && Directory.GetFiles(root).Length == count + 1);
    Directory.Delete(root, true);
}
Verify("Altyapı süreçleri listelenmez", ProcessList.IsInfrastructure(@"C:\x\conhost.exe") && ProcessList.IsInfrastructure(@"C:\x\opera_crashreporter.exe") && !ProcessList.IsInfrastructure(@"C:\x\TranslucentTB.exe"));
Verify("Başlangıç: yönetici komutuna tırnaklı ad verilmez", StartupApps.Quotable("Java Update Sched") && !StartupApps.Quotable("a\" /f") && !StartupApps.Quotable(@"a\"));
Verify("Başlangıç: mağaza kaydı klasöründeki programla eşleşir", new StartupEntry("A", "f\\t", "", "", true, true, StartupKind.Store, Folder: @"C:\Apps\A").Runs(@"C:\Apps\A\bin\a.exe") && !new StartupEntry("A", "f\\t", "", "", true, true, StartupKind.Store, Folder: @"C:\Apps\A").Runs(@"C:\Apps\AB\a.exe"));
{
    const string root = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\DeskWidgets.Test_x";
    using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root + @"\Task", true)) key.SetValue("State", 2, Microsoft.Win32.RegistryValueKind.DWord);
    try
    {
        var store = new StartupEntry("Deneme", @"DeskWidgets.Test_x\Task", "", "", true, true, StartupKind.Store);
        int State() { using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(root + @"\Task")!; return (int)key.GetValue("State")!; }
        Verify("Başlangıç: mağaza görevi kapatılır ve açılır", StartupApps.SetEnabled(store, false) && State() == 1 && StartupApps.SetEnabled(store, true) && State() == 2);
    }
    finally
    {
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(root, false);
    }
}
{
    // Kendi kullanıcımız için zararsız bir oturum açma görevi (yönetici gerektirmez); test sonunda kaldırılır.
    const string taskName = "DeskWidgetsTestTask";
    dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
    service.Connect();
    dynamic folder = service.GetFolder("\\");
    dynamic definition = service.NewTask(0);
    dynamic trigger = definition.Triggers.Create(9);
    trigger.UserId = Environment.UserDomainName + "\\" + Environment.UserName;
    definition.Actions.Create(0).Path = @"C:\Windows\System32\where.exe";
    folder.RegisterTaskDefinition(taskName, definition, 6, null, null, 3);
    try
    {
        StartupEntry FindTask() => StartupApps.Read().First(e => e.Kind == StartupKind.Task && e.Name == taskName);
        var found = FindTask();
        Verify("Başlangıç: oturum açma görevi listelenir", found.Enabled && !found.NeedsAdmin && found.Exe.EndsWith("where.exe", StringComparison.OrdinalIgnoreCase));
        Verify("Başlangıç: görev kapatılır ve açılır", StartupApps.SetEnabled(found, false) && !FindTask().Enabled && StartupApps.SetEnabled(FindTask(), true) && FindTask().Enabled);
    }
    finally
    {
        folder.DeleteTask(taskName, 0);
    }
}
Verify("Başlangıç komutundan exe yolu", StartupApps.ExtractExe("\"C:\\Program Files\\X\\x.exe\" --tray") == @"C:\Program Files\X\x.exe" && StartupApps.ExtractExe(@"C:\Tools\y.exe /silent") == @"C:\Tools\y.exe");
{
    const string testName = "DeskWidgetsTestEntry";
    using (var run = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) run.SetValue(testName, "\"C:\\Windows\\notepad.exe\"");
    try
    {
        var entry = StartupApps.Read().First(e => e.Name == testName);
        bool wasOn = entry.Enabled;
        Verify("Başlangıç: yeni kayıt açık görünür", wasOn && entry.CanToggle);
        StartupApps.SetEnabled(entry, false);
        Verify("Başlangıç: kapatılınca kapalı okunur", !StartupApps.Read().First(e => e.Name == testName).Enabled);
        StartupApps.SetEnabled(entry, true);
        Verify("Başlangıç: yeniden açılır", StartupApps.Read().First(e => e.Name == testName).Enabled);
    }
    finally
    {
        using var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
        run?.DeleteValue(testName, false);
        using var approved = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true);
        approved?.DeleteValue(testName, false);
    }
}
Verify("Kısa gösterim", ClaudeUsage.Short(321_000) == "321K" && ClaudeUsage.Short(15_600_000) == "15,6M" && ClaudeUsage.Short(999) == "999" || ClaudeUsage.Short(15_600_000) == "15.6M");
Verify("Kalan süre", ClaudeUsage.Remaining(TimeSpan.FromMinutes(159)) == "2s 39d" && ClaudeUsage.Remaining(TimeSpan.FromMinutes(45)) == "45d");

{
    string file = Path.Combine(Path.GetTempPath(), "dw-screentime-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        var screen = new ScreenTime(file);
        var day = new DateTime(2026, 12, 17, 10, 0, 0);
        screen.Add(day, @"C:\A\a.exe", false, 30);
        screen.Add(day, @"C:\A\a.exe", false, 20);
        screen.Add(day, @"C:\B\b.exe", false, 10);
        screen.Add(day, null, true, 40);
        screen.Add(day, null, false, 99); // program yok, boşta değil: sayılmaz
        screen.Add(day.AddDays(-2), @"c:\a\A.exe", false, 5);
        Verify("Ekran süresi: program başına toplanır", screen.Day(day).Apps[@"C:\A\a.exe"] == 50 && screen.Day(day).Active == 60);
        Verify("Ekran süresi: boşta ayrı sayılır", screen.Day(day).Idle == 40);
        var top = screen.Top(day, 3);
        Verify("Ekran süresi: günler birleşir, çoktan aza", top.Count == 2 && top[0].Value == 55 && top[1].Value == 10);
        Verify("Ekran süresi: aralık dışı gün sayılmaz", screen.Top(day, 2)[0].Value == 50);
        screen.Save();
        var again = new ScreenTime(file);
        Verify("Ekran süresi: kaydedilip geri okunur", again.Day(day).Active == 60 && again.Day(day).Idle == 40);
        again.Clear();
        Verify("Ekran süresi: silinir", !File.Exists(file) && !again.HasData);
        Verify("Ekran süresi: biçim", ScreenTime.Format(20) == "20sn" && ScreenTime.Format(45 * 60) == "45d" && ScreenTime.Format(4 * 3600 + 12 * 60) == "4s 12d");
    }
    finally { try { File.Delete(file); } catch (IOException) { } }
}

{
    string dir = Path.Combine(Path.GetTempPath(), "deskwidgets-test-conv-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    try
    {
        var pixels = new byte[40 * 30 * 4];
        for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = 200; pixels[i + 1] = 80; pixels[i + 2] = 20; pixels[i + 3] = i < 200 ? (byte)0 : (byte)255; }
        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(40, 30, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 160);
        string source = Path.Combine(dir, "foto.png");
        var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var f = File.Create(source)) png.Save(f);
        byte[] original = File.ReadAllBytes(source);

        string? jpg = FileConverter.ConvertImage(source, ImageKind.Jpg);
        Verify("Dönüştür: PNG → JPG yeni dosya", jpg is not null && jpg.EndsWith("foto.jpg") && File.Exists(jpg));
        Verify("Dönüştür: ikinci kez üzerine yazmaz", FileConverter.ConvertImage(source, ImageKind.Jpg) is { } again && again.EndsWith("foto (2).jpg") && File.Exists(jpg));
        Verify("Dönüştür: kaynak değişmez", File.ReadAllBytes(source).SequenceEqual(original));
        string? sameKind = FileConverter.ConvertImage(source, ImageKind.Png);
        Verify("Dönüştür: aynı biçim de yeni ad alır", sameKind is not null && sameKind.EndsWith("foto (2).png") && File.ReadAllBytes(source).SequenceEqual(original));
        string? small = FileConverter.ConvertImage(source, ImageKind.Jpg, maxSide: 20);
        using (var s = File.OpenRead(small!))
        {
            var frame = System.Windows.Media.Imaging.BitmapDecoder.Create(s, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
            Verify("Dönüştür: küçültme uzun kenarı 20 yapar", frame.PixelWidth == 20 && frame.PixelHeight == 15 && small!.Contains("(küçük)"));
        }
        string? big = FileConverter.ConvertImage(source, ImageKind.Png, maxSide: 500);
        using (var s = File.OpenRead(big!))
            Verify("Dönüştür: küçük resim büyütülmez", System.Windows.Media.Imaging.BitmapDecoder.Create(s, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0].PixelWidth == 40);
        string? pdf = FileConverter.ToPdf(new[] { source, jpg! });
        string pdfText = pdf is null ? "" : System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(pdf));
        Verify("PDF: iki sayfa, geçerli başlık ve son", pdf is not null && pdfText.StartsWith("%PDF-1.4") && pdfText.Contains("/Count 2") && pdfText.TrimEnd().EndsWith("%%EOF") && pdfText.Contains("/DCTDecode"));
        {
            // xref tablosundaki her konum gerçekten "N 0 obj" satırına işaret etmeli.
            int x = pdfText.LastIndexOf("startxref", StringComparison.Ordinal);
            int table = int.Parse(pdfText[(x + 10)..].Split('\n')[0]);
            var rows = pdfText[table..].Split('\n').Skip(3).TakeWhile(l => l.EndsWith(" n ")).ToList();
            bool offsetsOk = rows.Count == 2 + 3 * 2 && rows.Select((r, i) => pdfText[int.Parse(r[..10])..].StartsWith($"{i + 1} 0 obj")).All(b => b);
            Verify("PDF: xref konumları doğru", offsetsOk);
        }
        Verify("PDF: ikinci kez yeni ad", FileConverter.ToPdf(new[] { source }) is { } p2 && p2.EndsWith("foto.pdf") && FileConverter.ToPdf(new[] { source }) is { } p3 && p3.EndsWith("foto (2).pdf"));
        File.WriteAllText(Path.Combine(dir, "yazi.txt"), "merhaba");
        {
            // Sol yarısı kırmızı, "saat yönünde 90° döndür" işaretli yan fotoğraf: dik hâlinde kırmızı üstte olur.
            var stripes = new byte[40 * 30 * 3];
            for (int y = 0; y < 30; y++)
                for (int x = 0; x < 40; x++) stripes[(y * 40 + x) * 3 + (x < 20 ? 2 : 0)] = 255;
            var side = System.Windows.Media.Imaging.BitmapSource.Create(40, 30, 96, 96, System.Windows.Media.PixelFormats.Bgr24, null, stripes, 40 * 3);
            var tag = new System.Windows.Media.Imaging.BitmapMetadata("jpg");
            tag.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
            var jpeg = new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = 100 };
            jpeg.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(side, null, tag, null));
            var photo = Path.Combine(dir, "yan.jpg");
            using (var f = File.Create(photo)) jpeg.Save(f);
            var made = FileConverter.ConvertImage(photo, ImageKind.Png)!;
            using var s = File.OpenRead(made);
            var turned = System.Windows.Media.Imaging.BitmapDecoder.Create(s, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames[0];
            var bgr = new System.Windows.Media.Imaging.FormatConvertedBitmap(turned, System.Windows.Media.PixelFormats.Bgr24, null, 0);
            var top = new byte[3];
            var bottom = new byte[3];
            bgr.CopyPixels(new System.Windows.Int32Rect(15, 5, 1, 1), top, 3, 0);
            bgr.CopyPixels(new System.Windows.Int32Rect(15, 34, 1, 1), bottom, 3, 0);
            Verify("Dönüştür: EXIF yönü uygulanır", turned.PixelWidth == 30 && turned.PixelHeight == 40 && top[2] > 200 && bottom[0] > 200);
            var low = FileConverter.ConvertImage(made, ImageKind.Jpg, quality: 10)!;
            var high = FileConverter.ConvertImage(made, ImageKind.Jpg, quality: 100)!;
            Verify("Dönüştür: düşük kalite daha küçük dosya", new FileInfo(low).Length < new FileInfo(high).Length);
        }
        Verify("Dönüştür: resim olmayan dosya reddedilir", !FileConverter.IsImage(Path.Combine(dir, "yazi.txt")) && FileConverter.ConvertImage(Path.Combine(dir, "yazi.txt"), ImageKind.Png) is null && FileConverter.IsImage(source));
    }
    finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
}

{
    string Ev(params string[] lines) => "BEGIN:VEVENT\r\n" + string.Join("\r\n", lines) + "\r\nEND:VEVENT\r\n";
    string Cal(params string[] events) => "BEGIN:VCALENDAR\r\nVERSION:2.0\r\n" + string.Concat(events) + "END:VCALENDAR\r\n";
    var from = new DateTime(2026, 12, 1);
    var to = new DateTime(2027, 1, 31, 23, 59, 59);

    var single = IcsCalendar.Parse(Cal(Ev("UID:a", "DTSTART:20261218T150000Z", "DTEND:20261218T160000Z", "SUMMARY:Toplant\\, haftal\u0131k")), from, to);
    var expectedStart = TimeZoneInfo.ConvertTimeFromUtc(new DateTime(2026, 12, 18, 15, 0, 0), TimeZoneInfo.Local);
    Verify("ICS: UTC saat yerel saate çevrilir, kaçışlı metin çözülür", single.Count == 1 && single[0].Start == expectedStart && single[0].End == expectedStart.AddHours(1) && single[0].Title == "Toplant, haftal\u0131k");

    var istanbul = IcsCalendar.Parse(Cal(Ev("UID:b", "DTSTART;TZID=Europe/Istanbul:20261218T100000", "DTEND;TZID=Europe/Istanbul:20261218T110000", "SUMMARY:TZ")), from, to);
    var istanbulLocal = TimeZoneInfo.ConvertTime(new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.FromHours(3)), TimeZoneInfo.Local).DateTime;
    Verify("ICS: TZID dilimi yerel saate çevrilir", istanbul.Count == 1 && istanbul[0].Start == istanbulLocal);

    var allDay = IcsCalendar.Parse(Cal(Ev("UID:c", "DTSTART;VALUE=DATE:20261224", "DTEND;VALUE=DATE:20261225", "SUMMARY:Gün")), from, to);
    Verify("ICS: tüm gün olayı", allDay.Count == 1 && allDay[0].AllDay && allDay[0].Start == new DateTime(2026, 12, 24) && allDay[0].End == new DateTime(2026, 12, 25));

    var weekly = IcsCalendar.Parse(Cal(Ev("UID:d", "DTSTART:20261214T090000", "DTEND:20261214T093000", "RRULE:FREQ=WEEKLY;BYDAY=MO,WE;COUNT=4", "SUMMARY:Haftalık")), from, to);
    Verify("ICS: haftalık BYDAY + COUNT", weekly.Select(x => x.Start).SequenceEqual(new[] { new DateTime(2026, 12, 14, 9, 0, 0), new DateTime(2026, 12, 16, 9, 0, 0), new DateTime(2026, 12, 21, 9, 0, 0), new DateTime(2026, 12, 23, 9, 0, 0) }));

    var biweekly = IcsCalendar.Parse(Cal(Ev("UID:e", "DTSTART:20261214T090000", "RRULE:FREQ=WEEKLY;INTERVAL=2", "SUMMARY:İki haftada")), from, new DateTime(2027, 1, 20));
    Verify("ICS: INTERVAL=2", biweekly.Select(x => x.Start.Date).SequenceEqual(new[] { new DateTime(2026, 12, 14), new DateTime(2026, 12, 28), new DateTime(2027, 1, 11) }));

    var lastFriday = IcsCalendar.Parse(Cal(Ev("UID:f", "DTSTART:20261225T100000", "RRULE:FREQ=MONTHLY;BYDAY=-1FR", "SUMMARY:Ay sonu")), from, to);
    Verify("ICS: ayın son cuması", lastFriday.Select(x => x.Start.Date).SequenceEqual(new[] { new DateTime(2026, 12, 25), new DateTime(2027, 1, 29) }));

    var monthDay = IcsCalendar.Parse(Cal(Ev("UID:g", "DTSTART:20261215T080000", "RRULE:FREQ=MONTHLY", "SUMMARY:Ayın 15'i")), from, to);
    Verify("ICS: aylık, başlangıç gününde", monthDay.Select(x => x.Start.Date).SequenceEqual(new[] { new DateTime(2026, 12, 15), new DateTime(2027, 1, 15) }));

    var daily = IcsCalendar.Parse(Cal(Ev("UID:h", "DTSTART:20261218T080000", "RRULE:FREQ=DAILY;UNTIL=20261221T235959", "EXDATE:20261219T080000", "SUMMARY:Her gün")), from, to);
    Verify("ICS: UNTIL ve EXDATE", daily.Select(x => x.Start.Day).SequenceEqual(new[] { 18, 20, 21 }));

    var moved = IcsCalendar.Parse(Cal(
        Ev("UID:i", "DTSTART:20261214T090000", "RRULE:FREQ=DAILY;COUNT=3", "SUMMARY:Seri"),
        Ev("UID:i", "RECURRENCE-ID:20261215T090000", "DTSTART:20261215T140000", "SUMMARY:Seri (taşındı)")), from, to);
    Verify("ICS: değişen örnek asıl olayın yerini alır", moved.Count == 3 && moved.Count(x => x.Title == "Seri (taşındı)" && x.Start.Hour == 14) == 1 && moved.Count(x => x.Title == "Seri") == 2);

    var cancelled = IcsCalendar.Parse(Cal(Ev("UID:j", "DTSTART:20261218T080000", "STATUS:CANCELLED", "SUMMARY:İptal")), from, to);
    Verify("ICS: iptal edilen atlanır", cancelled.Count == 0);

    var join = IcsCalendar.Parse(Cal(Ev("UID:k", "DTSTART:20261218T080000", "SUMMARY:Görüşme", "DESCRIPTION:Katıl: https://meet.google.com/abc-defg-hij\\nSoru",
        " yok")), from, to);
    Verify("ICS: Meet bağlantısı bulunur (katlanmış satır dahil)", join.Count == 1 && join[0].JoinUrl == "https://meet.google.com/abc-defg-hij");
    var zoom = IcsCalendar.Parse(Cal(Ev("UID:l", "DTSTART:20261218T080000", "SUMMARY:Z", "LOCATION:https://us02web.zoom.us/j/123456789?pwd=abc")), from, to);
    Verify("ICS: Zoom bağlantısı konumdan bulunur", zoom.Count == 1 && zoom[0].JoinUrl!.StartsWith("https://us02web.zoom.us/j/123456789"));
    var outside = IcsCalendar.Parse(Cal(Ev("UID:m", "DTSTART:20250101T080000", "SUMMARY:Eski"), Ev("BROKEN", "DTSTART:zzz", "SUMMARY:Bozuk")), from, to);
    Verify("ICS: aralık dışı ve bozuk olay listeyi bozmaz", outside.Count == 0);
    {
        // Tekrar kuralını açıp günleri "gg.aa" listesi olarak verir.
        string Run(string start, string rule, DateTime? until = null) => string.Join(" ", IcsCalendar.Parse(Cal(Ev("UID:r", "DTSTART:" + start, "RRULE:" + rule, "SUMMARY:r")), from, until ?? to)
            .Select(x => x.Start.ToString("dd.MM", System.Globalization.CultureInfo.InvariantCulture)));
        Verify("ICS: BYSETPOS ayın son iş günü", Run("20261201T090000", "FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1") == "31.12 29.01");
        Verify("ICS: BYSETPOS ilk hafta sonu günü, COUNT ile", Run("20261201T090000", "FREQ=MONTHLY;BYDAY=SA,SU;BYSETPOS=1;COUNT=2") == "05.12 02.01");
        Verify("ICS: yıllık BYDAY sıra sayısı yıl içinde sayılır", Run("20260101T090000", "FREQ=YEARLY;BYDAY=-1TH") == "31.12"
            && Run("20260105T090000", "FREQ=YEARLY;BYDAY=2MO", new DateTime(2027, 1, 31)) == "11.01");
        Verify("ICS: yıllık BYMONTH + BYDAY ay içinde sayılır", Run("20250112T090000", "FREQ=YEARLY;BYMONTH=1;BYDAY=2SU") == "10.01");
        Verify("ICS: BYWEEKNO ilk ve son hafta", Run("20251229T090000", "FREQ=YEARLY;BYWEEKNO=1;BYDAY=MO") == "04.01"
            && Run("20261221T090000", "FREQ=YEARLY;BYWEEKNO=-1;BYDAY=MO") == "28.12");
        Verify("ICS: BYYEARDAY ve 13. cuma", Run("20260101T090000", "FREQ=YEARLY;BYYEARDAY=-1,1", new DateTime(2027, 1, 31)) == "31.12 01.01"
            && Run("20261101T090000", "FREQ=MONTHLY;BYDAY=FR;BYMONTHDAY=13", new DateTime(2027, 8, 31)) == "13.08");
        Verify("ICS: WKST iki haftada bir sınırını değiştirir", Run("20261201T090000", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU,SU;COUNT=4;WKST=MO") == "01.12 06.12 15.12 20.12"
            && Run("20261201T090000", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU,SU;COUNT=4;WKST=SU") == "01.12 13.12 15.12 27.12");
        var hourly = IcsCalendar.Parse(Cal(Ev("UID:s", "DTSTART:20200101T090000", "RRULE:FREQ=HOURLY;INTERVAL=6", "SUMMARY:s")), new DateTime(2026, 12, 18), new DateTime(2026, 12, 18, 23, 59, 0));
        var minutely = IcsCalendar.Parse(Cal(Ev("UID:t", "DTSTART:20261218T090000", "RRULE:FREQ=MINUTELY;INTERVAL=30;COUNT=3", "SUMMARY:t")), from, to);
        Verify("ICS: saatlik ve dakikalık", hourly.Select(x => x.Start.Hour).SequenceEqual(new[] { 3, 9, 15, 21 }) && minutely.Count == 3 && minutely[2].Start == new DateTime(2026, 12, 18, 10, 0, 0));
        var calOne = Cal(Ev("UID:u", "DTSTART:20261218T080000", "SUMMARY:Ortak"));
        var calTwo = Cal(Ev("UID:u", "DTSTART:20261218T080000", "SUMMARY:Ortak"), Ev("UID:v", "DTSTART:20261218T070000", "SUMMARY:Erken"));
        var merged = CalendarFeed.Merge(new[] { calOne, calTwo }, from, to);
        Verify("ICS: iki takvim birleşir, ortak olay bir kez", merged.Select(x => x.Title).SequenceEqual(new[] { "Erken", "Ortak" }));
        Verify("ICS: takvim adı", IcsCalendar.CalendarName("BEGIN:VCALENDAR\r\nX-WR-CALNAME:İş\r\n takvimi\r\nEND:VCALENDAR") == "İştakvimi" && IcsCalendar.CalendarName(calOne) is null);
    }
    var older = IcsCalendar.Parse(Cal(Ev("UID:n", "DTSTART:20200105T100000", "RRULE:FREQ=WEEKLY", "SUMMARY:Eskiden beri")), from, new DateTime(2026, 12, 14));
    Verify("ICS: adres: webcal https olur, http ve boş reddedilir", CalendarFeed.Normalize("webcal://x.com/a.ics") == "https://x.com/a.ics" && CalendarFeed.Normalize("http://x.com/a.ics") is null && CalendarFeed.Normalize("merhaba") is null);
    Verify("ICS: tatil takvimi adresi olduğu gibi kalır", CalendarFeed.Normalize(CalendarFeed.HolidayUrl) == CalendarFeed.HolidayUrl);
    Verify("ICS: yıllar önce başlayan yineleme aralıkta çıkar", older.Count == 2 && older[0].Start.DayOfWeek == DayOfWeek.Sunday);
}

Verify("Tema: çubuk zemini kartla aynı, özel ya da vurgu tonu",
    ThemeService.BarHex(new AppSettings { CardColor = "#D9112233" }) == "#D9112233"
    && ThemeService.BarHex(new AppSettings { BarColor = "#F2050507" }) == "#F2050507"
    && ThemeService.BarHex(new AppSettings { BarColor = "accent", Accent = "#FF6464" }) == "#E6722D2D");

Verify("Açık tema: açık kart ve çubuk rengi", ThemeService.IsLight("#F2F1F2F5") && !ThemeService.IsLight("#D91C1C22") && !ThemeService.IsLight("#20FFFFFF")
    && ThemeService.BarHex(new AppSettings { CardColor = "#F2F1F2F5", BarColor = "accent", Accent = "#FF6464" }) == "#F2FFD8D8"
    && ThemeService.BarHex(new AppSettings { CardColor = "#F2F1F2F5", BarColor = "#F2050507" }) == "#F2F1F2F5"
    && ThemeService.BarHex(new AppSettings { BarColor = "#40000000" }) == "#40000000");
Verify("Açık tema: beyaz katman siyaha, koyu zemin açığa döner", ThemeService.Lighten("#1FFFFFFF") == "#1F000000" && ThemeService.Lighten("#FFFFFFFF") == "#FF17171C"
    && ThemeService.Lighten("#FF17171C") == "#FFF4F4F6" && ThemeService.Lighten("#24000000") == "#24000000" && ThemeService.Lighten("#1DB954") == "#FF1DB954");

Parse("Yarın ve saat", "yarın 09:00 toplantı", new DateTime(2026, 12, 18, 9, 0, 0), "toplantı");
Parse("Bugün, geçmemiş saat", "bugün 18:30 spor", new DateTime(2026, 12, 17, 18, 30, 0), "spor");
Parse("Bugün, geçmiş saat reddedilir", "bugün 08:00 x", null, null);
Parse("Hafta günü (cuma)", "cuma 14:00 doktor", new DateTime(2026, 12, 18, 14, 0, 0), "doktor");
Parse("Bugünün gün adı, saat geçmişse haftaya", "perşembe 09:00 x", new DateTime(2026, 12, 24, 9, 0, 0), "x");
Parse("Tarih", "24.12 20:00 yemek", new DateTime(2026, 12, 24, 20, 0, 0), "yemek");
Parse("Geçmiş tarih ertesi yıla", "01.01 12:00 yılbaşı", new DateTime(2027, 1, 1, 12, 0, 0), "yılbaşı");
Parse("Geçersiz tarih saat sayılır", "31.02 12:00 x", null, null);
Parse("Noktalı saat hâlâ saat", "18.30 spor", new DateTime(2026, 12, 17, 18, 30, 0), "spor");
Parse("Göreli süre", "10 çay", new DateTime(2026, 12, 17, 10, 10, 0), "çay");
Parse("Saat dışı gün hatası", "yarın çay", null, null);
Parse("Seçili ileri gün", "18:30 spor", new DateTime(2026, 12, 20, 18, 30, 0), "spor", selected: new DateTime(2026, 12, 20));
Parse("Seçili gün bugünse eski davranış", "08:00 x", new DateTime(2026, 12, 18, 8, 0, 0), "x", selected: new DateTime(2026, 12, 17));
Parse("Seçili gün varken göreli süre", "5 çay", new DateTime(2026, 12, 17, 10, 5, 0), "çay", selected: new DateTime(2026, 12, 20));

// Windows tuşu: yalnızca tek başına bırakılınca Başlat paneli açılır.
{
    const int win = 0x5B, e = 0x45;
    var key = new LoneWinKey();
    Verify("Win tuşu: tek başına basıp bırakınca açar", !key.Feed(win, true) && key.Feed(win, false));
    Verify("Win tuşu: Win+E açmaz", !key.Feed(win, true) && !key.Feed(e, true) && !key.Feed(e, false) && !key.Feed(win, false));
    Verify("Win tuşu: tekrar eden basışlar birleşimi unutturmaz", !key.Feed(win, true) && !key.Feed(e, true) && !key.Feed(win, true) && !key.Feed(win, false));
    Verify("Win tuşu: birleşimden sonra tek basış yine açar", !key.Feed(win, true) && key.Feed(win, false));
    Verify("Win tuşu: basılışını görmediği bırakma açmaz", !key.Feed(win, false));
}

// Başlat paneli: sabitlenenleri sıralama ve son dosyaların seçimi.
{
    List<DockItem> Pins() => new() { new("a", "a"), new("b", "b"), new("c", "c") };
    string Order(List<DockItem> pins) => string.Concat(pins.Select(p => p.Id));
    var pins = Pins(); StartPanel.Move(pins, "a", "c");
    Verify("Başlat: öğe sağa taşınır", Order(pins) == "bca");
    pins = Pins(); StartPanel.Move(pins, "c", "a");
    Verify("Başlat: öğe sola taşınır", Order(pins) == "cab");
    pins = Pins(); StartPanel.Move(pins, "x", "a");
    Verify("Başlat: listede olmayan öğe sırayı bozmaz", Order(pins) == "abc");
    var picked = RecentFiles.Pick(new[] { "1", "", @"\\sunucu\x", "yok", "1", "2", "3" }, f => f != "yok", 2);
    Verify("Başlat: son dosyalar boş, ağ, yinelenen ve silinmişleri atlar", picked.SequenceEqual(new[] { "1", "2" }));
}

// Başlat paneli: mini takvim ve karşılama.
{
    var grid = StartPanel.MonthGrid(new DateTime(2026, 12, 19));
    Verify("Başlat: takvim 6 hafta ve pazartesiyle başlar", grid.Count == 42 && grid[0] == new DateTime(2026, 11, 30));
    Verify("Başlat: pazartesi başlayan ay ilk hücrede", StartPanel.MonthGrid(new DateTime(2026, 6, 10))[0] == new DateTime(2026, 6, 1));
    Verify("Başlat: karşılama saate göre", StartPanel.Greeting(8) == "Günaydın" && StartPanel.Greeting(20) == "İyi akşamlar" && StartPanel.Greeting(2) == "İyi geceler");
}

// Uygulama adları.
{
    Verify("Ad: paket eki atılır", AppNames.Clean("WhatsApp.Root") == "WhatsApp");
    Verify("Ad: uzantı atılır", AppNames.Clean("steam.exe") == "steam");
    Verify("Ad: teknik ek atılır", AppNames.Clean("Wallpaper Engine User Interface") == "Wallpaper Engine" && AppNames.Clean("Opera GX Internet Browser") == "Opera GX");
    Verify("Ad: adın parçası olan nokta kalır", AppNames.Clean("Node.js") == "Node.js" && AppNames.Clean("Paint.NET") == "Paint.NET");
    var known = new HashSet<string> { "Wallpaper Engine" };
    Verify("Ad: başlatıcı ana uygulamayla birleşir", AppNames.Merge("Wallpaper Engine Launcher", known) == "Wallpaper Engine");
    Verify("Ad: tek başına başlatıcı adı kalır", AppNames.Merge("Minecraft Launcher", known) == "Minecraft Launcher");
    Verify("Ad: kullanıcının verdiği ad korunur", new DockItem("Benim.exe", "x") { Renamed = true }.Label == "Benim.exe" && new DockItem("WhatsApp.Root", "x").Label == "WhatsApp");
}

// Uygulama ikonları: küçük ikonun etrafındaki boş çerçeve atılır.
{
    byte[] Canvas(bool frame, int from, int to)
    {
        var px = new byte[64 * 64 * 4];
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
                if ((frame && (x == 0 || y == 0 || x == 63 || y == 63)) || (x >= from && x < to && y >= from && y < to))
                    px[(y * 64 + x) * 4 + 3] = 255;
        return px;
    }
    var area = DeskWidgets.Docking.ShellIcon.Content(Canvas(true, 24, 40), 64, 64, out bool framed);
    Verify("İkon: çerçeveli küçük resim bulunur", framed && area.X == 24 && area.Width == 16);
    area = DeskWidgets.Docking.ShellIcon.Content(Canvas(false, 4, 60), 64, 64, out framed);
    Verify("İkon: normal ikon olduğu gibi kırpılır", !framed && area.X == 4 && area.Width == 56);
    area = DeskWidgets.Docking.ShellIcon.Content(Canvas(true, 4, 60), 64, 64, out framed);
    Verify("İkon: büyük resimli çerçeve korunur", !framed && area.Width == 64);
}

// Başlat paneli: gruplar, son eklenenler ve çalıştır.
{
    var pins = new List<DockItem> { new("a", "a"), new("b", "b"), new("c", "c") };
    StartPanel.AddToGroup(pins, pins[1], "group:1", "Oyunlar");
    Verify("Grup: öğenin yerinde açılır", pins.Count == 3 && pins[1].Children?.Single().Id == "b" && pins[1].Label == "Oyunlar");
    StartPanel.AddToGroup(pins, pins[0], "group:1");
    Verify("Grup: var olan gruba eklenir", pins.Count == 2 && pins[0].Children!.Count == 2);
    Verify("Grup: içindekiler sabitli sayılır", string.Concat(StartPanel.Flatten(pins).Select(p => p.Id)) == "bac");
    StartPanel.Remove(pins, "b");
    StartPanel.Remove(pins, "a");
    Verify("Grup: boşalan grup silinir", pins.Count == 1 && pins[0].Id == "c");

    var drag = new List<DockItem> { new("a", "a"), new("b", "b"), new("c", "c"), new("d", "d") };
    StartPanel.DropOn(drag, "c", "a", true, "group:s");
    Verify("Sürükle grupla: hedefin yerinde, önce hedef", string.Join(",", drag.Select(p => p.Id)) == "group:s,b,d" && string.Concat(drag[0].Children!.Select(p => p.Id)) == "ac");
    StartPanel.DropOn(drag, "d", "group:s", true, "group:x");
    Verify("Sürükle grupla: var olan gruba eklenir", drag.Count == 2 && drag[0].Children!.Count == 3);
    StartPanel.DropOn(drag, "group:s", "b", true, "group:x");
    Verify("Sürükle grupla: grup gruba girmez, sırası değişir", string.Join(",", drag.Select(p => p.Id)) == "b,group:s" && drag[1].Children!.Count == 3);
    StartPanel.DropOn(drag, "a", "b", true, "group:x");
    StartPanel.DropOn(drag, "b", "b", true, "group:x");
    Verify("Sürükle grupla: grup içindeki ve kendisi değişmez", drag.Count == 2 && drag[1].Children!.Count == 3);
    Verify("Sürükle grupla: orta grup, kenar sıra", StartPanel.IntoGroup(40, 80) && !StartPanel.IntoGroup(10, 80) && !StartPanel.IntoGroup(70, 80));

    var apps = new List<InstalledApp> { new("Yeni", "1"), new("Eski", "2") };
    var today = new DateTime(2026, 12, 19);
    var added = RecentApps.Pick(new[] { ("Yeni", today.AddDays(-1)), ("Eski", today.AddDays(-40)), ("Bilinmeyen", today) }, apps, today, 3);
    Verify("Son eklenenler: yalnızca yeni ve listedekiler", added.Count == 1 && added[0].Id == "1");

    Verify("Çalıştır: sistem programı bulunur", CommandEngine.Runnable("regedit")?.EndsWith("regedit.exe", StringComparison.OrdinalIgnoreCase) == true);
    Verify("Çalıştır: sıradan yazı ve ağ yolu sayılmaz", CommandEngine.Runnable("merhaba dünya") is null && CommandEngine.Runnable(@"\\sunucu\pay") is null);

    var hash = new string('a', 64);
    Verify("İndirici: toplam dosya adına göre bulunur", Downloader.Checksum($"{new string('b', 64)}  diger.zip\n{hash} *arac.exe\n", "arac.exe") == hash);
    Verify("İndirici: tek toplamlı dosya kabul edilir", Downloader.Checksum($"Algorithm : SHA256\nHash      : {hash}\n", "x.zip") == hash);
    Verify("İndirici: adı olmayan toplam reddedilir", Downloader.Checksum($"{hash}  a\n{hash}  b\n", "c") is null);
    var built = Downloader.Arguments(" https://ornek.com/v?x=1 ", DownloadFormat.P720, @"C:\a", @"C:\b");
    Verify("İndirici: bağlantı seçeneklerden sonra verilir", built[^2] == "--" && built[^1] == "https://ornek.com/v?x=1" && built.Contains("res:720,fps,vcodec:h264,acodec:m4a"));
    Verify("İndirici: MP3 sese dönüştürür", Downloader.Arguments("https://ornek.com/v", DownloadFormat.Mp3, "a", "b").Contains("mp3"));
    var step = Downloader.ParseProgress("PROGRESS| 42.5%|  3.1MiB/s|00:12");
    Verify("İndirici: ilerleme satırı okunur", step is { Percent: 42.5, Speed: "3.1MiB/s", Eta: "00:12" } && Downloader.ParseProgress("PROGRESS|N/A|x|y") is null);
    Verify("İndirici: yalnızca web bağlantısı", Downloader.IsWebUrl("https://youtu.be/abc") && !Downloader.IsWebUrl("--exec calc") && !Downloader.IsWebUrl("file:///c:/x.txt") && !Downloader.IsWebUrl("merhaba"));
    var folder = Directory.CreateTempSubdirectory("deskwidgets-test-").FullName;
    File.WriteAllText(Path.Combine(folder, "a.mp4"), "");
    Verify("İndirici: var olan dosyanın üzerine yazılmaz", Path.GetFileName(Downloader.Unique(folder, "a.mp4")) == "a (2).mp4");
    Directory.Delete(folder, true);

    var asked = BrowserBridge.Parse("""{"url":"https://ornek.com/a.m3u8","format":"720","referer":"https://ornek.com/izle","title":"Bölüm 1\r\nX-Kotu: 1","userAgent":"UA"}""");
    Verify("Köprü: geçerli istek çözülür", asked is { Format: DownloadFormat.P720, Referer: "https://ornek.com/izle", Title: "Bölüm 1X-Kotu: 1" });
    Verify("Köprü: web dışı adres ve bilinmeyen biçim reddedilir",
        BrowserBridge.Parse("""{"url":"file:///c:/a","format":"720"}""") is null && BrowserBridge.Parse("""{"url":"https://a.com/v","format":"exe"}""") is null && BrowserBridge.Parse("bozuk") is null);
    Verify("Köprü: yalnızca kendi eklentimiz sunucu sayılır",
        BrowserBridge.IsHostLaunch(new[] { $"chrome-extension://{BrowserBridge.ExtensionId}/", "--parent-window=0" }) && !BrowserBridge.IsHostLaunch(new[] { "chrome-extension://baska/" }));
    Verify("İndirici: sayfa başlığı güvenli dosya adı olur", Downloader.SafeName("..\\a/b: 100% <x>?") == "a b 100% x");
    var named = Downloader.Arguments("https://ornek.com/a.m3u8", DownloadFormat.Best, "a", "b", "https://ornek.com/", "UA", "Yüzde 100%");
    Verify("İndirici: akışta referans ve ad kullanılır", named.Contains("--referer") && named.Contains("Yüzde 100%%.%(ext)s") && named[^2] == "--");

    Verify("Düğme: adres çubuğu bağlantıya çevrilir", VideoLinks.Address("youtube.com/watch?v=x") == "https://youtube.com/watch?v=x" && VideoLinks.Address("kedi videoları") is null && VideoLinks.Address("opera://settings") is null);
    Verify("Düğme: video sayfaları tanınır", VideoLinks.IsVideoPage("https://www.youtube.com/watch?v=x") && VideoLinks.IsVideoPage("https://instagram.com/reel/abc/") && !VideoLinks.IsVideoPage("https://www.youtube.com/") && !VideoLinks.IsVideoPage("https://ornek.com/youtube.com/watch?v=x"));
    Verify("Düğme: DRM'li sitelerde çıkmaz", VideoLinks.IsProtected("https://www.netflix.com/watch/1") && !VideoLinks.IsProtected("https://ornek.com/netflix.com"));

    var uhd = Downloader.Arguments("https://ornek.com/v", DownloadFormat.P2160, "a", "b", subtitles: true);
    Verify("İndirici: 4K 60 fps ve altyazı", uhd.Contains("res:2160,fps,vcodec:h264,acodec:m4a") && uhd.Contains("--embed-subs") && uhd[^1] == "https://ornek.com/v");
    Verify("İndirici: seste altyazı istenmez", !Downloader.Arguments("https://ornek.com/v", DownloadFormat.Mp3, "a", "b", subtitles: true).Contains("--embed-subs"));
    Verify("Köprü: 4K ve altyazı çözülür", BrowserBridge.Parse("{\"url\":\"https://ornek.com/v\",\"format\":\"2160\",\"subtitles\":true}") is { Format: DownloadFormat.P2160, Subtitles: true });

    Verify("Duvar kâğıdı: dosya türleri tanınır", Wallpaper.KindOf("a.JPG") == WallpaperKind.Image && Wallpaper.KindOf("b.webm") == WallpaperKind.Media && Wallpaper.KindOf("c.avi") == WallpaperKind.Legacy && Wallpaper.KindOf("d.html") == WallpaperKind.Web && Wallpaper.KindOf("e.exe") is null);
    var projects = Directory.CreateTempSubdirectory("deskwidgets-test-wp-").FullName;
    var shown = Environment.ProcessPath!;
    Verify("Duvar kâğıdı: açılışta geri koyma kararı",
        !Wallpaper.Reverted(shown, shown, null) && !Wallpaper.Reverted(shown, @"C:\a.png", null) &&
        Wallpaper.Reverted("", @"C:\a.png", null) && Wallpaper.Reverted(shown, @"C:\a.png", shown) &&
        Wallpaper.Reverted(@"C:\Themes\WallpaperEngineOverride_x.jpg", @"C:\a.png", null));
    Verify("Retired wallpaper presets ignored", Wallpaper.Resolve("dwscene:Aurora") is null);
    var retired = Path.Combine(projects,"old.dwscene");
    File.WriteAllText(retired,"{}");
    Verify("Retired files ignored and preserved", Wallpaper.Resolve(retired) is null && File.Exists(retired));
    string Project(string name, string json)
    {
        var folder = Directory.CreateDirectory(Path.Combine(projects, name)).FullName;
        File.WriteAllText(Path.Combine(folder, "v.mp4"), "x");
        File.WriteAllText(Path.Combine(folder, "project.json"), json);
        return folder;
    }
    Verify("Duvar kâğıdı: Wallpaper Engine video projesi", Wallpaper.Resolve(Project("v", "{\"type\":\"Video\",\"file\":\"v.mp4\",\"title\":\"Deniz\"}")) is { Kind: WallpaperKind.Media, Title: "Deniz" });
    Verify("Scene rejects incorrect entry", Wallpaper.Resolve(Project("s", "{\"type\":\"scene\",\"file\":\"v.mp4\"}")) is null);
    var sceneDir = Project("Golf R", """{"type":"Scene","file":"scene.json","title":"Golf R"}""");
    Verify("Missing scene rejected", Wallpaper.Resolve(sceneDir) is null);
    File.WriteAllText(Path.Combine(sceneDir, "scene.json"), "{}");
    Verify("Unpacked scene ignored", Wallpaper.Resolve(sceneDir) is null);
    var pkg = Path.Combine(sceneDir,"scene.pkg");
    File.WriteAllText(pkg,"fixture");
    Verify("Packed scene ignored and preserved", Wallpaper.Resolve(sceneDir) is null && File.Exists(pkg));
    var webDir = Project("web", """{"type":"web","file":"index.html"}""");
    File.WriteAllText(Path.Combine(webDir,"index.html"),"<html></html>");
    Verify("Wallpaper Engine web projects remain supported",Wallpaper.Resolve(webDir)?.Kind==WallpaperKind.Web);
    Verify("Application rejected", Wallpaper.Resolve(Project("app", """{"type":"application","file":"v.mp4"}""")) is null);
    Verify("Duvar kâğıdı: klasör dışı dosya reddedilir", Wallpaper.Resolve(Project("k", "{\"type\":\"video\",\"file\":\"..\\\\v\\\\v.mp4\"}")) is null);
    Directory.Delete(projects, recursive: true);
}

Console.WriteLine(failed == 0 ? "Tüm testler geçti." : $"{failed} test başarısız.");
return failed == 0 ? 0 : 1;

void Test(string name, Action<string, DesktopTidier> body)
{
    var temp = Directory.CreateTempSubdirectory("deskwidgets-test-").FullName;
    var root = Directory.CreateDirectory(Path.Combine(temp, "masaustu")).FullName;
    try
    {
        body(root, new DesktopTidier(root, Path.Combine(temp, "undo.json"), collection: ""));
        Console.WriteLine($"GEÇTİ  {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"KALDI  {name}: {ex.Message}");
    }
    finally
    {
        foreach (var file in Directory.GetFiles(temp, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(temp, true);
    }
}

// İçerik olarak dosyanın ilk adını yazar; böylece karışma fark edilir.
static void Write(string root, params string[] names)
{
    foreach (var name in names)
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, name);
    }
}

static List<TidyMove> Tidy(DesktopTidier tidier)
{
    var moves = new List<TidyMove>();
    foreach (var item in tidier.Plan(includeShortcuts: false)) tidier.Move(item, moves);
    return moves;
}

static void Expect(string root, params string[] names)
{
    var actual = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
        .Select(p => Path.GetRelativePath(root, p).Replace('\\', '/')).Order(StringComparer.Ordinal).ToList();
    var wanted = names.Order(StringComparer.Ordinal).ToList();
    Check(actual.SequenceEqual(wanted), $"beklenen [{string.Join(", ", wanted)}], bulunan [{string.Join(", ", actual)}]");
}

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

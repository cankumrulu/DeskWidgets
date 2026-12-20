// Dosyalara dokunan tek parça olan DesktopTidier'ın testleri. Paket gerektirmez:
//   dotnet run --project tests/DeskWidgets.Tests
// Her test kendi geçici klasöründe çalışır; gerçek masaüstüne dokunulmaz.
using DeskWidgets.Core;
using DeskWidgets.Tools;

int failed = 0;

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
Verify("Altyapı süreçleri listelenmez", ProcessList.IsInfrastructure(@"C:\x\conhost.exe") && ProcessList.IsInfrastructure(@"C:\x\opera_crashreporter.exe") && !ProcessList.IsInfrastructure(@"C:\x\TranslucentTB.exe"));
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
    var older = IcsCalendar.Parse(Cal(Ev("UID:n", "DTSTART:20200105T100000", "RRULE:FREQ=WEEKLY", "SUMMARY:Eskiden beri")), from, new DateTime(2026, 12, 14));
    Verify("ICS: adres: webcal https olur, http ve boş reddedilir", CalendarFeed.Normalize("webcal://x.com/a.ics") == "https://x.com/a.ics" && CalendarFeed.Normalize("http://x.com/a.ics") is null && CalendarFeed.Normalize("merhaba") is null);
    Verify("ICS: yıllar önce başlayan yineleme aralıkta çıkar", older.Count == 2 && older[0].Start.DayOfWeek == DayOfWeek.Sunday);
}

Verify("Tema: çubuk zemini kartla aynı, özel ya da vurgu tonu",
    ThemeService.BarHex(new AppSettings { CardColor = "#D9112233" }) == "#D9112233"
    && ThemeService.BarHex(new AppSettings { BarColor = "#F2050507" }) == "#F2050507"
    && ThemeService.BarHex(new AppSettings { BarColor = "accent", Accent = "#FF6464" }) == "#E6722D2D");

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

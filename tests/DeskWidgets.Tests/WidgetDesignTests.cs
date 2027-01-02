using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Widgets.Calendar;
using DeskWidgets.Widgets.Todo;
using DeskWidgets.Widgets.Weather;

/// <summary>Hava, takvim ve yapılacaklar kartlarını örnek veriyle çizer; ağ ve kullanıcı ayarı kullanmaz.</summary>
internal static class WidgetDesignTests
{
    internal static void Run(string output)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { Draw(output); } catch (Exception ex) { failure = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Exception("Widget çizimi", failure);
    }

    private static void Shot(string path, params WidgetBase[] widgets)
    {
        var row = new WrapPanel { Width = 1120, Background = new SolidColorBrush(Color.FromRgb(0x4A, 0x5A, 0x78)) };
        foreach (var widget in widgets)
        {
            widget.VerticalAlignment = VerticalAlignment.Top;
            widget.Margin = new Thickness(6, 20, 6, 6);
            row.Children.Add(widget);
        }
        var window = new Window { Content = row, SizeToContent = SizeToContent.WidthAndHeight, ShowActivated = false, Left = -3000, Top = 0, WindowStyle = WindowStyle.None };
        window.Show();
        var frame = new DispatcherFrame();
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        var image = new RenderTargetBitmap((int)(row.ActualWidth * 1.5), (int)(row.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
        image.Render(row);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (var file = File.Create(path)) png.Save(file);
        window.Close();
    }

    private static void Draw(string output)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        ThemeService.Apply(new AppSettings { ThemeStyle = "crystal-obsidian" });

        var now = new DateTime(2026, 10, 14, 9, 0, 0);
        var weather = new WeatherWidget();
        var days = Enumerable.Range(0, 4).Select(i => new DailyForecast(DateOnly.FromDateTime(now).AddDays(i),
            new[] { 0, 2, 63, 73 }[i], 14 - i, 9 - i)).ToList();
        void Render(bool day, int code) => typeof(WeatherWidget).GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(string), typeof(WeatherData) })!
            .Invoke(weather, new object[] { "İstanbul", new WeatherData(12, 11, 70, 8, code, day, days) });
        Render(false, 1);

        var calendar = new CalendarWidget();
        calendar.Render(now, new CalendarWidget.Entry[]
        {
            new(now.AddHours(1.5), "Tasarım toplantısı", false), new(now.AddDays(1), "Uzun bir etkinlik adı kartın dışına taşmamalı", false),
        });
        if (CalendarWidget.Upcoming(now, new CalendarWidget.Entry[] { new(now.AddHours(-1), "geçti", false), new(now.Date, "gün boyu", true) }).Count != 1)
            throw new Exception("Geçmiş etkinlik süzülmedi");
        if (CalendarWidget.DayLabel(now, now.AddDays(6)).Any(char.IsDigit) || !CalendarWidget.DayLabel(now, now.AddDays(7)).Any(char.IsDigit))
            throw new Exception("Uzak etkinlik tarihsiz kaldı");
        var lines = new DeskWidgets.Widgets.Lyrics.LyricLine[] { new(TimeSpan.FromSeconds(10), "bir"), new(TimeSpan.FromSeconds(20), ""), new(TimeSpan.FromSeconds(30), "iki") };
        string At(int second) => DeskWidgets.Core.TopBarWindow.LyricAt(lines, TimeSpan.FromSeconds(second));
        if (At(5) != "♪" || At(10) != "bir" || At(25) != "♪" || At(99) != "iki")
            throw new Exception("Şarkı sözü satırı yanlış");
        LiveTimers.Set("uzun", "Odak", TimeSpan.FromMinutes(25), TimeSpan.FromMinutes(25));
        LiveTimers.Set("kısa", "Hızlı", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
        if (LiveTimers.Next(DateTime.Now)?.Title != "Hızlı" || LiveTimers.Next(DateTime.Now.AddMinutes(6))?.Title != "Odak" || LiveTimers.Next(DateTime.Now.AddHours(1)) is not null)
            throw new Exception("Geri sayım sırası yanlış");
        if (LiveTimers.Short(TimeSpan.FromSeconds(45)) != "45" || LiveTimers.Short(TimeSpan.FromSeconds(1490)) != "25")
            throw new Exception("Balondaki süre yanlış");
        const string mine = @"C:\uygulama\DeskWidgets.exe";
        string? Other(string? command) => StartupHelper.OtherCopy(command, mine, _ => true);
        if (Other(null) is not null || Other($"\"{mine}\"") is not null || Other(mine.ToUpperInvariant()) is not null
            || Other(@"""C:\eski\DeskWidgets.exe"" --resume-awake") != @"C:\eski\DeskWidgets.exe"
            || Other(@"C:\eski\DeskWidgets.exe") != @"C:\eski\DeskWidgets.exe" || Other(@"""C:\x\baska.exe""") is not null
            || StartupHelper.OtherCopy(@"C:\yok\DeskWidgets.exe", mine, _ => false) is not null)
            throw new Exception("Açılış kopyası denetimi yanlış");

        LiveTimers.Restore(new Reminder[] { new(now.AddMinutes(3), "5 dakika doldu"), new(now.AddMinutes(-1), "10 dakika doldu"),
            new(now.AddMinutes(9), "süt al"), new(now.AddMinutes(40), "25 dakika doldu") }, now);
        if (LiveTimers.Next(now) is not { Total.TotalMinutes: 5 } restored || restored.Title.Length == 0)
            throw new Exception("Bekleyen zamanlayıcı geri kurulmadı");

        DateTime? Due(string text) => TimeInput.Parse(text, now);   // 14.10.2026 09:00
        if (Due("15:30") != now.Date.AddHours(15.5) || Due("08:00") != now.Date.AddDays(1).AddHours(8)
            || Due("20.10 10:00") != new DateTime(2026, 10, 20, 10, 0, 0) || Due("1.01 10:00") != new DateTime(2027, 1, 1, 10, 0, 0)
            || Due("31.02 10:00") is not null || Due("25:00") is not null || Due("yarın") is not null)
            throw new Exception("Görev zamanı yanlış okunuyor");
        if (TimeInput.ParseEntry("15:30 diş hekimi", now) is not { Text: "diş hekimi" } added || added.When != now.Date.AddHours(15.5)
            || TimeInput.ParseEntry("20.10 09:00 sınav", now)?.When != new DateTime(2026, 10, 20, 9, 0, 0)
            || TimeInput.ParseEntry("diş hekimi", now) is not null || TimeInput.ParseEntry("15:30", now) is not null)
            throw new Exception("Takvim girdisi yanlış okunuyor");
        var clearGlass = new AppSettings { ThemeStyle = "crystal-obsidian", GlassOpacity = 50, GlassShine = 0 };
        ThemeService.Apply(clearGlass);
        if (ThemeService.Brush(ThemeService.CardHex).Color.A != 127)
            throw new Exception("Cam opaklığı uygulanmadı");
        ThemeService.Apply(new AppSettings { ThemeStyle = "crystal-obsidian" });
        FocusMode.Start();
        if (!FocusMode.Active || !FocusMode.Silences("copy") || FocusMode.Silences("timer") || LiveTimers.Next(DateTime.Now) is null)
            throw new Exception("Odak modu başlamadı");
        FocusMode.Stop();
        if (FocusMode.Active || FocusMode.Silences("copy"))
            throw new Exception("Odak modu bitmedi");

        var clock = new DeskWidgets.Widgets.Clock.ClockWidget();
        clock.OnStart();
        var timer = new DeskWidgets.Widgets.Timer.TimerWidget();
        timer.OnStart();
        ((RingGauge)timer.FindName("Progress")).Value = 35;
        var note = new DeskWidgets.Widgets.Note.NoteWidget();
        note.Config.Settings["text"] = "Arkadaşın bilgisayarında dene, sonra yeni sürümü yayınla";
        note.OnStart();
        var launcher = new DeskWidgets.Widgets.Launcher.LauncherWidget();
        launcher.Config.Settings["items"] = """[{"Name":"Belgeler","Target":"C:\\Windows"},{"Name":"github.com","Target":"https://github.com"},{"Name":"Not Defteri","Target":"C:\\Windows\\notepad.exe"}]""";
        launcher.OnStart();

        var todo = new TodoWidget();
        todo.Config.Settings["items"] = """[{"Text":"E-posta","Done":true},{"Text":"Sunumu hazırla","Done":false},{"Text":"Spor","Done":false}]""";
        todo.OnStart();

        var system = new DeskWidgets.Widgets.SystemMonitor.SystemWidget();
        void Text(string name, string value) => ((TextBlock)system.FindName(name)).Text = value;
        void Ring(string name, double value) => ((RingGauge)system.FindName(name)).Value = value;
        Text("CpuText", "%24"); Ring("CpuRing", 24); Text("CpuTempText", "61 °C");
        Text("RamText", "%68"); Ring("RamRing", 68); Text("RamDetailText", "10,4 / 15,3 GB");
        Text("GpuText", "%7"); Ring("GpuRing", 7); Text("GpuTempText", "47 °C");
        ((ColumnDefinition)system.FindName("GpuSlot")).Width = new GridLength(1, GridUnitType.Star);

        var currency = new DeskWidgets.Widgets.Currency.CurrencyWidget();
        var history = (Dictionary<string, List<double>>)typeof(DeskWidgets.Widgets.Currency.CurrencyWidget)
            .GetField("_history", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(currency)!;
        history["USD"] = new() { 50.9, 51.2, 51.1, 51.5, 51.8 };
        history["EUR"] = new() { 55.1, 54.6, 54.9, 54.8, 54.7 };
        history["GBP"] = new() { 65.0, 65.4, 65.2, 65.7, 65.9 };
        typeof(DeskWidgets.Widgets.Currency.CurrencyWidget).GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!.Invoke(currency, null);

        var music = new DeskWidgets.Widgets.NowPlaying.NowPlayingWidget();
        var art = new DrawingVisual();
        using (var dc = art.RenderOpen()) dc.DrawRectangle(new LinearGradientBrush(Colors.DeepPink, Colors.MidnightBlue, 45), null, new Rect(0, 0, 96, 96));
        var bitmap = new RenderTargetBitmap(96, 96, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(art);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var cover = new BitmapImage();
        using (var memory = new MemoryStream())
        {
            encoder.Save(memory);
            memory.Position = 0;
            cover.BeginInit(); cover.CacheOption = BitmapCacheOption.OnLoad; cover.StreamSource = memory; cover.EndInit();
        }
        typeof(DeskWidgets.Widgets.NowPlaying.NowPlayingWidget).GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(DeskWidgets.Widgets.NowPlaying.MediaSnapshot) })!
            .Invoke(music, new object[] { new DeskWidgets.Widgets.NowPlaying.MediaSnapshot("Afterglow", "Mira Vale", "Spotify", false,
                TimeSpan.FromSeconds(74), TimeSpan.FromSeconds(190), DateTimeOffset.Now, cover, "Spotify", TimeSpan.Zero, true) });
        ((DeskWidgets.Widgets.NowPlaying.WaveBar)music.FindName("Progress")).Value = 39;

        // İki resim: tek pencere ekran yüksekliğine sığmaz.
        // Aygıt pilleri: bağlı olmayan elenir, aynı aygıt bir kez görünür.
        var devices = DeskWidgets.Tools.DeviceBattery.Pick(new (string, object?, object?)[]
        {
            ("Kulaklık Hands-Free AG", (byte)70, true), ("Kulaklık", (byte)70, true), ("Fare", (byte)9, false), ("Boş", null, true),
        });
        if (devices is not [{ Name: "Kulaklık", Percent: 70 }]) throw new Exception("Aygıt pili süzme yanlış");

        var request = DeskWidgets.Tools.HidBattery.RazerRequest(0x1F);
        var answer = (byte[])request.Clone();
        (answer[1], answer[10]) = (0x02, 128);
        if (request is not { Length: 91 } || request[89] != (2 ^ 0x07 ^ 0x80) || DeskWidgets.Tools.HidBattery.RazerPercent(answer) != 50 ||
            DeskWidgets.Tools.HidBattery.RazerPercent(request) is not null) throw new Exception("Razer pil raporu yanlış");
        var ask = DeskWidgets.Tools.HidBattery.HeadsetRequest(0x60);
        var reply = (byte[])ask.Clone();
        (reply[11], reply[12], reply[13]) = (1, 1, 80);
        if (ask[62] != 0xC7 || DeskWidgets.Tools.HidBattery.HeadsetPercent(reply, 0x60) != 80 ||
            DeskWidgets.Tools.HidBattery.HeadsetPercent(ask, 0x60) is not null) throw new Exception("Kulaklık pil raporu yanlış");
        // Sahte Logitech: 2 numarada 0x1004 pil ve 20 harflik ad; diğer numaralar susar.
        const string mouseName = "PRO X SUPERLIGHT 2 X";
        byte[]? Fake(byte[] q)
        {
            if (q[1] != 2) return null;
            var a = (byte[])q.Clone();
            Array.Clear(a, 4, 16);
            int feature = q[4] << 8 | q[5];
            if (q[2] == 0) a[4] = (byte)(feature == 0x1004 ? 6 : feature == 0x0005 ? 3 : 0);
            else if (q[2] == 6 && q[3] >> 4 == 1) a[4] = 55;
            else if (q[2] == 3 && q[3] >> 4 == 0) a[4] = (byte)mouseName.Length;
            else if (q[2] == 3) System.Text.Encoding.ASCII.GetBytes(mouseName.Substring(q[4], Math.Min(16, mouseName.Length - q[4]))).CopyTo(a, 4);
            return a;
        }
        if (DeskWidgets.Tools.HidBattery.LogitechDevice(2, Fake, "yedek") is not { Name: mouseName, Percent: 55 } ||
            DeskWidgets.Tools.HidBattery.LogitechDevice(1, Fake, "yedek") is not null ||
            DeskWidgets.Tools.HidBattery.FromVoltage(3850) != 50 || DeskWidgets.Tools.HidBattery.Scale(128, 0, 255) != 50 ||
            DeskWidgets.Tools.HidBattery.Scale(0, 0, 100) is not null) throw new Exception("Logitech ya da standart pil okuması yanlış");
        foreach (var device in Task.Run(DeskWidgets.Tools.DeviceBattery.ReadAsync).GetAwaiter().GetResult()) Console.WriteLine($"Pil: {device.Name} %{device.Percent}");

        // QR dışarıdaki bir okuyucuyla denetlensin diye dosyaya yazılır.
        var samples = new[] { "a", "http://192.168.100.200:65535/0123456789abcdef01234567", new string('ş', 20), new string('x', 106) };
        for (int n = 0; n < samples.Length; n++)
        {
            var picture = new System.Windows.Media.DrawingVisual();
            var image = DeskWidgets.Tools.QrCode.Draw(samples[n]);
            using (var dc = picture.RenderOpen()) dc.DrawImage(image, new System.Windows.Rect(0, 0, image.Width * 6, image.Height * 6));
            var code = new System.Windows.Media.Imaging.RenderTargetBitmap((int)image.Width * 6, (int)image.Height * 6, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            code.Render(picture);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(code) } };
            using var stream = File.Create(Path.Combine(output, $"qr{n}.png"));
            png.Save(stream);
            File.WriteAllText(Path.Combine(output, $"qr{n}.txt"), samples[n]);
        }

        // Telefona gönderme: yanlış anahtar 404, doğru anahtar dosyanın aynısı; kapanınca dinleme biter.
        var shared = Path.Combine(output, "gönder ölçü.bin");
        var content = System.Security.Cryptography.RandomNumberGenerator.GetBytes(3_000_000);
        File.WriteAllBytes(shared, content);
        Task.Run(async () =>
        {
            using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var share = new DeskWidgets.Tools.PhoneShare(shared, System.Net.IPAddress.Loopback);
            var sent = new TaskCompletionSource();
            share.Sent += () => sent.TrySetResult();
            var root = share.Url[..share.Url.LastIndexOf('/')];
            if ((await client.GetAsync(root + "/yanlis")).StatusCode != System.Net.HttpStatusCode.NotFound) throw new Exception("Yanlış anahtar kabul edildi");
            var answer = await client.GetAsync(share.Url);
            if (!(await answer.Content.ReadAsByteArrayAsync()).AsSpan().SequenceEqual(content) ||
                answer.Content.Headers.ContentDisposition?.FileNameStar != "gönder ölçü.bin") throw new Exception("Dosya bozuk gitti");
            await sent.Task.WaitAsync(TimeSpan.FromSeconds(5));
            share.Dispose();
            try { await client.GetAsync(share.Url); throw new Exception("Paylaşım kapanmadı"); }
            catch (System.Net.Http.HttpRequestException) { }
        }).GetAwaiter().GetResult();

        // Metin düz yazı olarak görünür, uzun bağlantı yönlendirir; gelen yollar ve ZIP denetlenir.
        var note1 = Path.Combine(output, "metin.txt");
        File.WriteAllText(note1, "çilek yağı");
        Task.Run(async () =>
        {
            using var client = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) };
            using var words = new DeskWidgets.Tools.PhoneShare(note1, System.Net.IPAddress.Loopback, text: true);
            var answer = await client.GetAsync(words.Url);
            if (await answer.Content.ReadAsStringAsync() != "çilek yağı" || answer.Content.Headers.ContentType?.MediaType != "text/plain"
                || answer.Content.Headers.ContentDisposition is not null) throw new Exception("Metin düz yazı gitmedi");
            using var link = new DeskWidgets.Tools.PhoneShare(note1, System.Net.IPAddress.Loopback, redirect: "https://example.com/uzun");
            if ((await client.GetAsync(link.Url)).Headers.Location?.AbsoluteUri != "https://example.com/uzun") throw new Exception("Bağlantı yönlendirmedi");

            // Gönder menüsünün kanalı: ayrı bir adla, açık uygulamaya dokunmadan.
            var pipe = "DeskWidgets.PhoneTest." + Environment.ProcessId;
            var got = new TaskCompletionSource<string>();
            DeskWidgets.Tools.BrowserBridge.Listen(pipe, line => { got.TrySetResult(line); return Task.FromResult("tamam"); });
            var reply = await Task.Run(() => DeskWidgets.Tools.BrowserBridge.Forward(System.Text.Json.JsonSerializer.Serialize(new[] { Path.GetFullPath(note1), "göreli.txt" }), pipe));
            var paths = DeskWidgets.Tools.PhoneShare.ParsePaths(await got.Task.WaitAsync(TimeSpan.FromSeconds(5)));
            if (reply != "tamam" || paths.Count != 1 || paths[0] != Path.GetFullPath(note1) || DeskWidgets.Tools.PhoneShare.ParsePaths("{x").Count != 0)
                throw new Exception("Gönder menüsü kanalı yolları aktaramadı");
        }).GetAwaiter().GetResult();
        var zipFolder = Path.Combine(output, "zip");
        var zip = DeskWidgets.Tools.MediaConverter.Zip(new[] { Path.GetFullPath(shared), Path.GetFullPath(note1) }, Path.GetFullPath(zipFolder));
        using (var archive = System.IO.Compression.ZipFile.OpenRead(zip!))
            if (archive.Entries.Count != 2 || Path.GetDirectoryName(zip) != Path.GetFullPath(zipFolder)) throw new Exception("ZIP geçici klasöre yapılmadı");
        File.Delete(zip!);

        // Telefondan alma: sayfa gelir; ad güvenli hale gelir, üzerine yazılmaz, yarım dosya kalmaz.
        var inbox = Path.Combine(output, "gelen");
        if (Directory.Exists(inbox)) Directory.Delete(inbox, true);
        Task.Run(async () =>
        {
            using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var share = DeskWidgets.Tools.PhoneShare.Inbox(inbox, System.Net.IPAddress.Loopback);
            var texts = new List<string>();
            share.TextReceived += texts.Add;
            if (!(await client.GetStringAsync(share.Url)).Contains("type=\"file\"")) throw new Exception("Yükleme sayfası gelmedi");
            async Task<System.Net.HttpStatusCode> Post(string action, byte[] body) =>
                (await client.PostAsync(share.Url + action, new System.Net.Http.ByteArrayContent(body))).StatusCode;
            var name = "/file?name=" + Uri.EscapeDataString("..\\..\\fotoğraf.jpg");
            if (await Post(name, content) != System.Net.HttpStatusCode.OK || await Post(name, new byte[] { 1 }) != System.Net.HttpStatusCode.OK)
                throw new Exception("Dosya alınamadı");
            if (!File.ReadAllBytes(Path.Combine(inbox, "fotoğraf.jpg")).AsSpan().SequenceEqual(content) || !File.Exists(Path.Combine(inbox, "fotoğraf (2).jpg")))
                throw new Exception("Gelen dosya bozuk ya da üzerine yazıldı");
            if (await Post("/text", System.Text.Encoding.UTF8.GetBytes("merhaba")) != System.Net.HttpStatusCode.OK || texts is not ["merhaba"])
                throw new Exception("Metin alınamadı");
            if (await Post("x/file?name=a", new byte[] { 1 }) != System.Net.HttpStatusCode.NotFound) throw new Exception("Yanlış anahtar dosya yazdı");
            // Yarıda kesilen yükleme.
            var uri = new Uri(share.Url);
            using (var raw = new System.Net.Sockets.TcpClient())
            {
                await raw.ConnectAsync(uri.Host, uri.Port);
                await raw.GetStream().WriteAsync(System.Text.Encoding.ASCII.GetBytes($"POST {uri.AbsolutePath}/file?name=yarim.bin HTTP/1.1\r\nContent-Length: 5000\r\n\r\nabc"));
            }
            await Task.Delay(500);
            if (Directory.GetFiles(inbox).Length != 2) throw new Exception("Yarım ya da fazladan dosya kaldı");
            share.Dispose();
        }).GetAwaiter().GetResult();
        foreach (var (given, safe) in new[] { ("a/b\\c.txt", "c.txt"), ("CON.txt", "_CON.txt"), ("..", "dosya"), ("x:y?.png", "x_y_.png") })
            if (DeskWidgets.Tools.PhoneShare.SafeName(given) != safe) throw new Exception($"Güvensiz ad: {given} → {DeskWidgets.Tools.PhoneShare.SafeName(given)}");

        // Seçme ve QR pencereleri açılır, "Kapat" gerçekten kapatır.
        foreach (var (name, open) in new (string, Action)[] { ("telefon-secim", DeskWidgets.Tools.PhoneShare.Choose), ("telefon-qr", () => DeskWidgets.Tools.PhoneShare.ShowText("https://example.com")), ("telefon-al", DeskWidgets.Tools.PhoneShare.Receive) })
        {
            var before = app.Windows.Cast<System.Windows.Window>().ToHashSet();
            open();
            var window = app.Windows.Cast<System.Windows.Window>().Single(w => !before.Contains(w));
            window.UpdateLayout();
            var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            picture.Render((System.Windows.Media.Visual)window.Content);
            var shotFile = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(picture) } };
            using (var stream = File.Create(Path.Combine(output, name + ".png"))) shotFile.Save(stream);
            var close = (System.Windows.Controls.Button)((System.Windows.Controls.StackPanel)((System.Windows.Controls.StackPanel)window.Content).Children[^1]).Children[0];
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            close.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if (!closed) throw new Exception(name + ": Kapat pencereyi kapatmadı");
        }
        Console.WriteLine("PASS: telefona gönderme (metin, bağlantı, Gönder kanalı, ZIP, pencereler)");

        // Karıştırıcı: gerçek oturumları okur (ses değiştirmez) ve panel kurulur.
        var mixer = DeskWidgets.Core.ControlCenter.Mixer();
        foreach (var entry in DeskWidgets.Widgets.NowPlaying.VolumeService.Apps()) Console.WriteLine($"Karıştırıcı: {entry.Name} %{entry.Level * 100:0}{(entry.Muted ? " sessiz" : "")}");
        var holder = new System.Windows.Window { Content = mixer, SizeToContent = System.Windows.SizeToContent.WidthAndHeight, WindowStyle = System.Windows.WindowStyle.None,
            Background = DeskWidgets.Core.ThemeService.Tone("#FF1C1C22"), Foreground = DeskWidgets.Core.ThemeService.Ink, ShowInTaskbar = false };
        holder.Show();
        holder.UpdateLayout();
        var shot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)holder.ActualWidth, (int)holder.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        shot.Render(holder);
        var mixed = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(shot) } };
        using (var stream = File.Create(Path.Combine(output, "mixer.png"))) mixed.Save(stream);
        holder.Close();

        Shot(Path.Combine(output, "widgets.png"), weather, calendar, todo, system, currency, music);
        Shot(Path.Combine(output, "widgets2.png"), clock, timer, note, launcher);
        Console.WriteLine($"Kartlar: {weather.ActualHeight:0} / {calendar.ActualHeight:0} / {todo.ActualHeight:0}");
        app.Shutdown();
    }
}

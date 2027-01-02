using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;

internal static class TopBarOverflowUiTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run(string? output)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() => { try { CheckWindows(output); } catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); failure?.Throw();
    }
    private static void CheckWindows(string? output)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        if (Environment.GetCommandLineArgs().Contains("--software-probe"))
            RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        var settings = new AppSettings { FirstRunDone = true, TourDone = true, HiddenBarItems = new() { "weather", "media" }, DockItems = new() };
        ThemeService.Apply(settings);
        var manager = new WidgetManager(settings); using var assistant = new AssistantService(manager);
        int opened = 0; var bar = new TopBarWindow(manager, assistant, () => opened++);
        Rect placed = Rect.Empty;
        bar.Placed += rect => placed = rect;
        void Check(bool ok, string text) { if (!ok) throw new Exception(text); Console.WriteLine("PASS: " + text); }
        try
        {
            bar.Show(); Pump(350);
            if (!bar.IsVisible)
            {
                // Exercise the visible layout in this test even during a full-screen video.
                bar.Show();
                Call(bar,"RefreshVisibleBar");
                Pump(30);
            }
            Check(placed.Width > 0 && placed.Height > 0, "İlk yerleşim geçerli ekran sınırları bildiriyor");
            Check(((TextBlock)typeof(TopBarWindow).GetField("_load",Private)!.GetValue(bar)!).Text.Contains("CPU"),
                "İlk açılışta canlı değerler doluyor");
            ((AppBar)typeof(TopBarWindow).GetField("_appBar", Private)!.GetValue(bar)!).Dispose();
            var timer = (DispatcherTimer)typeof(TopBarWindow).GetField("_timer", Private)!.GetValue(bar)!; timer.Stop();
            if (!bar.IsVisible) { bar.Visibility=Visibility.Visible; Pump(60); timer.Stop(); }
            var now = DateTime.Now; var snapshot = new RateLimitSnapshot(new(42, now.AddHours(2)), new(19, now.AddDays(2)), now);
            typeof(UsageService).GetProperty("ClaudeAccountLimits")!.SetValue(null, snapshot);
            typeof(UsageService).GetProperty("CodexLimits")!.SetValue(null, snapshot);
            ((TextBlock)typeof(TopBarWindow).GetField("_app", Private)!.GetValue(bar)!).Text = "Örnek uygulama";
            ((TextBlock)typeof(TopBarWindow).GetField("_title", Private)!.GetValue(bar)!).Text = "Uzun pencere başlığı · örnek çalışma alanı";
            var items = (Dictionary<string, FrameworkElement>)typeof(TopBarWindow).GetField("_items", Private)!.GetValue(bar)!;
            void Layout(double width) { bar.Width = width; Pump(80); Call(bar, "UpdateResponsiveLayout"); bar.UpdateLayout(); }
            void Fits()
            {
                var rectangles = items.Values.Where(element => element.IsVisible && element.ActualWidth > 0).Select(element => element.TransformToAncestor(bar).TransformBounds(new Rect(element.RenderSize))).ToArray();
                Check(rectangles.All(rect => rect.Left >= -1 && rect.Right <= bar.ActualWidth + 1), $"WPF üst çubuk {bar.ActualWidth:0} genişlikte sınırlar içinde");
                bool overlap = false;
                for (int i = 0; i < rectangles.Length; i++) for (int j = i + 1; j < rectangles.Length; j++) { var intersection = Rect.Intersect(rectangles[i], rectangles[j]); if (!intersection.IsEmpty && intersection.Width > 1 && intersection.Height > 1) overlap = true; }
                Check(!overlap, $"WPF üst çubuk {bar.ActualWidth:0} genişlikte öğeler örtüşmez");
            }
            foreach (double width in new[] { 1400d, 900d, 640d, 400d, 260d }) { Layout(width); Fits(); }
            Check(bar.OverflowedItems.Contains("claude") && bar.OverflowedItems.Contains("codex"), "Çok dar çubukta Claude/Codex taşma menüsüne alınır");
            Check(!bar.OverflowedItems.Contains("weather") && !bar.OverflowedItems.Contains("media"), "Kullanıcının gizlediği öğeler taşma menüsüne sızmaz");
            Call(bar, "ShowOverflow"); Pump(80);
            Popup Popup() => (Popup)typeof(TopBarWindow).GetField("_openPopup", Private)!.GetValue(bar)!;
            var popup = Popup();
            var buttons = Descendants(popup.Child).OfType<Button>().ToArray();
            var command = buttons.Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Komut kutusu");
            command.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(opened == 1 && !popup.IsOpen, "Taşma menüsündeki komut kutusu düğmesi asıl eylemi çalıştırır");
            Call(bar, "ShowOverflow"); Pump(80); popup = Popup();
            Descendants(popup.Child).OfType<Button>().Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Claude Code kullanımı").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(80); var quota = Popup();
            Check(quota.IsOpen && Descendants(quota.Child).OfType<UsageDetailsView>().Any() && quota.PlacementTarget == bar.OnboardingElement("overflow"), "Claude ayrıntısı gizli öğe yerine görünür taşma düğmesine bağlanır");
            Check(Descendants(quota.Child).OfType<TextBlock>().Any(text => text.Text == "Bağlı · kullanım güncel"), "Kota kartı güncel bağlantı durumunu açıkça gösterir");
            quota.IsOpen = false;
            Call(bar, "ShowOverflow"); Pump(80);
            Descendants(Popup().Child).OfType<Button>().Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Codex kullanımı").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(80);
            Check(Popup().IsOpen && Descendants(Popup().Child).OfType<TextBlock>().Any(text => text.Text == "Codex kullanımı"), "Codex kartı da taşma menüsünden doğru sağlayıcıyla açılır");
            Popup().IsOpen = false;
            Layout(1400);
            Check(!bar.OverflowedItems.Contains("claude") && items["claude"].IsVisible, "Ekran genişleyince kota öğesi üst çubuğa geri döner");
            Check(settings.HiddenBarItems.SequenceEqual(new[] { "weather", "media" }), "Uyarlama kayıtlı görünürlük tercihlerini değiştirmez");
            if (output is not null)
            {
                Directory.CreateDirectory(output); Save(bar, Path.Combine(output, "topbar-wide.png"));
                Layout(640); Save(bar, Path.Combine(output, "topbar-narrow.png"));
                Call(bar, "ShowOverflow"); Pump(80); Save(Popup().Child, Path.Combine(output, "overflow-menu.png")); Popup().IsOpen = false;
                ThemeService.Apply(new AppSettings { CardColor = "#FFF7F7F7" }); Layout(640); Save(bar, Path.Combine(output, "topbar-light.png"));
            }
            ThemeService.Apply(settings);
            Layout(1400);
            CheckAdaptive(app, bar, output, Check);
            ThemeService.Apply(settings);
            Pump(520);
            settings.HiddenBarItems.Remove("media");
            Call(bar,"ApplyItems");
            ((TextBlock)typeof(TopBarWindow).GetField("_song",Private)!.GetValue(bar)!).Text = "Afterglow — Mira Vale";
            foreach (double w in new[] { 1920d,1536d,1280d,960d,640d,400d,260d })
            {
                Layout(w); Fits();
                if (items["media"].IsVisible)
                {
                    double middle = items["media"].TranslatePoint(new Point(items["media"].ActualWidth/2,0),bar).X;
                    Check(Math.Abs(middle-bar.ActualWidth/2)<1.5,"Müzik kapsülü merkezde");
                }
            }
            Layout(1536);
            var savedOrder=settings.BarOrder;
            settings.BarOrder=PanelWindow.MoveBarItem(settings,"clock","media",false);
            Call(bar,"ApplyItems");
            Layout(1536); Fits();
            Check(items["clock"].IsVisible && items["clock"].TranslatePoint(new Point(),bar).X<bar.ActualWidth/2,"Saat sol kapsüle taşındı");
            settings.BarOrder=savedOrder;
            Call(bar,"ApplyItems");
            Layout(1536);
            bar.SetLoad(1,9); bar.UpdateLayout();
            var before = items["claude"].TranslatePoint(new Point(),bar).X;
            bar.SetLoad(100,100); bar.UpdateLayout();
            Check(items["load"].IsVisible && before == items["claude"].TranslatePoint(new Point(),bar).X, "CPU ve RAM değişimi komşu öğeleri kaydırmıyor");
            if (output != null) Save(bar,Path.Combine(output,"glass.png"));
            object? Field(string key)=>typeof(TopBarWindow).GetField(key,Private)!.GetValue(bar);
            var quickButton=(Button)((Border)items["load"]).Child;
            quickButton.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Right)
                { RoutedEvent=UIElement.PreviewMouseRightButtonUpEvent });
            Pump(120);
            var quick=Popup();
            Check(quick.IsOpen && Descendants(quick.Child).OfType<TextBlock>().Any(t=>t.Text.Contains("GB")), "Sağ tıkla sistem özeti açılır");
            Check(Descendants(quick.Child).OfType<TextBlock>().Any(t=>t.Text.Contains("kaldı")), "Özette limit geri sayımı var");
            Check(((Border)items["download"]).Child.AllowDrop,"İndirici bağlantı kabul eder");
            if (output!=null) Save(quick.Child,Path.Combine(output,"quick.png"));
            quick.IsOpen=false;
            Pump(60);
            Check(Field("_refreshQuick")==null,"Özet kapanınca güncelleme bırakılır");
            var battery=(TextBlock)Field("_battery")!;
            battery.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left)
                { RoutedEvent=UIElement.MouseLeftButtonUpEvent });
            Pump(180);
            var batteries=Popup();
            Check(batteries.IsOpen && Descendants(batteries.Child).OfType<TextBlock>().Any(t=>t.Text=="Cihazlar ve pil"),
                "Pile sol tıklama doğrudan cihazları açar");
            batteries.IsOpen=false;
            Pump(60);
            Check(Field("_refreshQuick")==null,"Pil paneli kapanınca yenileme bırakılır");
            foreach (var (key,title,_) in IslandEvents.Options)
            {
                IslandEvents.Send(key,title,42);
                Check((string?)Field("_eventKey")==key && items["media"].Opacity==0,"Dynamic Island · "+key);
            }
            IslandEvents.Send("volume","Ses  65%",65);
            Pump(280);
            if (output != null) Save(bar,Path.Combine(output,"activity.png"));
            var card=(Border)Field("_activity")!;
            Check(Math.Abs(card.TranslatePoint(new Point(card.ActualWidth/2,0),bar).X-bar.ActualWidth/2)<1.5,"Etkinlik ortalanır");
            typeof(TopBarWindow).GetField("_until",Private)!.SetValue(bar,0L);
            Call(bar,"TickEvents");
            Check(items["media"].Opacity==1 && !card.IsVisible,"Süre bitince müziğe döner");
            var demo=new DownloadJob { Url="https://example.org", Folder="", Format=DownloadFormat.Best,
                Percent=42, Status="%42  ·  8 MB/s  ·  00:13" };
            Downloader.Jobs.Add(demo);
            // Müzik yokken ilerleme kapsülün içinde görünür (müzik varken balon, aşağıda sınanır).
            typeof(TopBarWindow).GetField("_snapshot",Private)!.SetValue(bar,null);
            Call(bar,"TickEvents");
            Check(((TextBlock)Field("_eventText")!).Text==demo.Status,"İndirici hızı ve süre kapsüle ulaştı");
            demo.Finished=true;
            Call(bar,"TickEvents");
            Check(((TextBlock)Field("_eventText")!).Text==DeskWidgets.Core.Localization.T("İndirme tamamlandı"),"İndirme sonucu gösterildi");
            Downloader.Jobs.Remove(demo);
            demo.Cancel.Dispose();
            Call(bar,"ClearEvent");
            settings.HiddenActivities.Add("copy");
            IslandEvents.Send("copy","test");
            Check(!card.IsVisible,"Kapalı etkinlik görünmez");
            settings.IslandActivities=false;
            Call(bar,"SyncEvents");
            IslandEvents.Send("volume","test");
            Check(!card.IsVisible && Field("_audio")==null,"Ana anahtar ses dinleyicisini bırakır");
            settings.IslandActivities=true;
            Call(bar,"SyncEvents");
            // Müzik yokken kapsül kartları gezer ve hiçbir yoldan panel açmaz.
            settings.Reminders.Add(new Reminder(DateTime.Now.AddHours(2),"Toplantı"));
            var song=(TextBlock)Field("_song")!;
            bar.StepIdle(1); var firstCard=song.Text; double firstWidth=song.Width;
            bar.StepIdle(1); var secondCard=song.Text;
            Check(firstCard!=secondCard && firstWidth==TopBarWindow.IdleWidth && song.Width==firstWidth,"Boş kapsül sabit genişlikte kart değiştirir");
            Check(bar.IdleCards(DateTime.Now).Any(c=>c.Id=="event" && c.Text.Contains("Toplantı")),"Yaklaşan hatırlatıcı kart olur");
            Call(bar,"TogglePlayer");
            Check(Field("_player")==null,"Boş kapsül panel açmaz");
            settings.HiddenIdleCards.AddRange(["date","weather","event"]);
            bar.StepIdle(1);
            Check(bar.IdleCards(DateTime.Now).Count==0 && song.Text==DeskWidgets.Core.Localization.T("Müzik"),"Kartlar kapalıyken yalnızca müzik yazar");
            settings.HiddenIdleCards.Clear();
            settings.Reminders.Clear();
            var load=(TextBlock)Field("_load")!;
            var number=new FormattedText("CPU %100",System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                new Typeface(load.FontFamily,load.FontStyle,load.FontWeight,load.FontStretch),load.FontSize,Brushes.White,1);
            Check(number.Width<=load.Width,"CPU %100 sabit alana sığar");
            typeof(TopBarWindow).GetField("_snapshot",Private)!.SetValue(bar,
                new DeskWidgets.Widgets.NowPlaying.MediaSnapshot("Afterglow","Mira Vale","Test",true,TimeSpan.FromSeconds(30),
                    TimeSpan.FromMinutes(3),DateTimeOffset.Now,null,"test",TimeSpan.Zero,true));
            Call(bar,"TogglePlayer"); Pump(260);
            var player = Popup();
            Check(player.IsOpen && Descendants(player.Child).OfType<DeskWidgets.Widgets.NowPlaying.WaveBar>().Single().IsEnabled,"Müzik paneli ve zaman çizgisi açılıyor");
            if (output != null) Save(player.Child,Path.Combine(output,"player.png"));
            var running=new DownloadJob { Url="https://example.org", Folder="", Format=DownloadFormat.Best,
                Percent=42, Status="%42  ·  8 MB/s  ·  00:13" };
            Downloader.Jobs.Add(running);
            Call(bar,"TickEvents"); Pump(260);
            var bubble=(Grid?)Field("_bubble");
            if (bubble!=null)
            {
                Check(items["media"].Opacity==1 && (string?)bubble.ToolTip==running.Status,"İndirme müziği kapatmadan balonda görünür");
                if (output != null) Save(bar,Path.Combine(output,"bubble.png"));
                running.Finished=true;
                Call(bar,"TickEvents");
                Check(Field("_bubble")!=null,"Biten indirme kısa onay gösterir");
                typeof(TopBarWindow).GetField("_bubbleDoneAt",Private)!.SetValue(bar,1L);
                Call(bar,"TickEvents");
                Check(Field("_bubble")==null,"Onaydan sonra balon kaldırılır");
            }
            else Check(false,"Etkinlik balonu oluşturuldu");
            Downloader.Jobs.Remove(running);
            running.Cancel.Dispose();
            player.IsOpen=false;
            using (var process=System.Diagnostics.Process.GetCurrentProcess())
                Console.WriteLine($"UI sample: private {process.PrivateMemorySize64/1048576d:F1} MiB, peak WS {process.PeakWorkingSet64/1048576d:F1} MiB, CPU {process.TotalProcessorTime.TotalMilliseconds:F0} ms");
            bar.Close();
            Check(Field("_audio")==null && !(bool)Field("_listening")!,"Etkinlik abonelikleri kapandı");
            Check(!timer.IsEnabled, "Üst çubuk kapanınca mevcut zamanlayıcı durur");
        }
        finally { if (bar.IsVisible) bar.Close(); app.Shutdown(); Dispatcher.CurrentDispatcher.InvokeShutdown(); }
    }
    private static void CheckAdaptive(Application app, TopBarWindow bar, string? output, Action<bool, string> check)
    {
        bool motion = SystemParameters.ClientAreaAnimation;
        // Ayrı ayar ve boş kaydetme: gerçek kullanıcı ayarına dokunulmaz.
        var look = new AppSettings { FirstRunDone = true, TourDone = true, DockItems = new() };
        var manager = new WidgetManager(look, _ => { });
        var shell = Descendants(bar).OfType<GlassBorder>().First(border => border.IsVisible && border.ActualWidth > 40);
        GradientStopCollection Surface() => ((LinearGradientBrush)app.Resources["GlassSurface"]).GradientStops;

        manager.SetTheme(style: "minimal"); Pump(620);
        check(Surface().Select(stop => stop.Color).Distinct().Count() == 1, "Minimal stil düz yüzey kullanır");
        shell.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
        check(!shell.Lit, "Minimal stilde imleç ışığı yok");
        manager.SetTheme(accent: "#FF5C9D", style: "dynamic"); 
        if (motion)
        {
            Pump(100);
            check(!((SolidColorBrush)app.Resources["Accent"]).IsFrozen, "Renk değişimi yumuşak geçiş kullanır");
        }
        Pump(620);
        check(((SolidColorBrush)app.Resources["Accent"]).IsFrozen && ((LinearGradientBrush)app.Resources["GlassSurface"]).IsFrozen,
            "Geçiş bitince donuk fırça kalır");
        shell.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
        check(shell.Lit == motion, "İmleç ışığı azaltılmış hareket tercihine uyar");
        shell.Light(new Point(30, 12)); bar.UpdateLayout(); Pump(60);
        if (output != null) { Directory.CreateDirectory(output); Save(bar, Path.Combine(output, "theme-dynamic.png")); }
        shell.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent });
        check(!shell.Lit, "Fare ayrılınca ışık bırakılır");

        foreach (var tone in new[] { "light", "clear", "dark" })
        {
            manager.SetTheme(style: "glass", tone: tone); Pump(620);
            check(ThemeService.Light == (tone == "light") || tone == "clear", "Cam tonu uygulandı · " + tone);
            if (tone == "light")
            {
                var title = (TextBlock)typeof(TopBarWindow).GetField("_title", Private)!.GetValue(bar)!;
                check(((SolidColorBrush)title.Foreground).Color.R < 60, "Açık tonda çubuk yazıları yeniden başlatmadan koyulaşır");
            }
            if (output != null) Save(bar, Path.Combine(output, "theme-" + tone + ".png"));
        }
        check(look.CardColor == new AppSettings().CardColor, "Ton kayıtlı kart rengini değiştirmez");

        var menu = new ContextMenu { Items = { new MenuItem { Header = "Örnek" }, new Separator(), new MenuItem { Header = "İkinci", IsChecked = true } } };
        menu.PlacementTarget = shell; menu.IsOpen = true; Pump(200);
        var chrome = Descendants(menu).OfType<Border>().First();
        check(ReferenceEquals(chrome.Background, app.Resources["GlassPopup"]) && ReferenceEquals(chrome.BorderBrush, app.Resources["GlassRim"]),
            "Sağ tık menüsü açılır panellerle aynı yüzeyi kullanır");
        if (output != null) Save(menu, Path.Combine(output, "theme-menu.png"));
        menu.IsOpen = false;
    }

    private static void Call(TopBarWindow bar, string name) => typeof(TopBarWindow).GetMethod(name, Private)!.Invoke(bar, null);
    private static void Pump(int milliseconds) { var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) }; timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static void Save(UIElement element, string path) { element.UpdateLayout(); var size = element.RenderSize; var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32); bitmap.Render(element); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(path); encoder.Save(file); }
}

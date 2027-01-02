using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Docking;
using DeskWidgets.Tools;

internal static class DockBehaviorUiTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run(string? snapshot)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { CheckWindows(snapshot); } catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); failure?.Throw();
    }
    private static void CheckWindows(string? snapshot)
    {
        bool benchmark=Environment.GetCommandLineArgs().Contains("--zoom-probe");
        if (benchmark) RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        var settings = new AppSettings { FirstRunDone = true, TourDone = true, DockAutoHide = false, DockItems = new() };
        ThemeService.Apply(settings);
        var manager = new WidgetManager(settings);
        var dock = new DockWindow(manager);
        int changes = 0;
        var view = new DockBehaviorView(settings, () => { changes++; Call(dock, "Refresh"); });
        var window = new Window { Title = "Dock davranış testi", Content = new ScrollViewer { Content = view }, Width = 570, Height = 670 };
        window.SetResourceReference(Window.BackgroundProperty, "PopupBackground");
        window.SetResourceReference(Window.ForegroundProperty, "TextPrimary");
        using var child = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "DeskWidgets.Tests.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, ArgumentList = { "--dock-lifetime-child" } })!;
        try
        {
            if (!child.StandardOutput.ReadLineAsync().Wait(TimeSpan.FromSeconds(10))) throw new Exception("Test süreci hazır değil.");
            dock.Show(); window.Show(); Pump(300);
            var dockTimer = (DispatcherTimer)typeof(DockWindow).GetField("_timer", Private)!.GetValue(dock)!;
            if (FullscreenDetector.IsFullscreenAppActive())
            {
                // The following assertions exercise a visible shelf, independently of the foreground app.
                dockTimer.Stop();
                dock.Show();
                Pump(50);
            }
            void Check(bool ok, string text) { if (!ok) throw new Exception(text); Console.WriteLine("PASS: " + text); }
            var buttons = Descendants(view).OfType<Button>().ToArray();
            Button Find(string name) => buttons.Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == name);
            void Click(string name) { Find(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(50); }
            var job = new DownloadJob { Url="https://example.org", Folder="", Format=DownloadFormat.Best, Percent=50 };
            Downloader.Jobs.Add(job);
            Call(dock, "UpdateDownloads");
            var ring = (System.Windows.Shapes.Ellipse)typeof(DockWindow).GetField("_ring",Private)!.GetValue(dock)!;
            Check(ring.IsVisible && Math.Abs(ring.StrokeDashArray[0]*2-ring.StrokeDashArray[1])<.01, "Dock indirme halkası yarı dolu");
            job.Finished = true;
            Call(dock,"UpdateDownloads");
            Check(!ring.IsVisible,"Biten indirme halkası gizlendi");
            Downloader.Jobs.Clear();
            Call(dock, "Fan", dock.OnboardingShelf, new List<DockItem>{new("Deneme","example")});
            var popup = (System.Windows.Controls.Primitives.Popup)typeof(DockWindow).GetField("_fan",Private)!.GetValue(dock)!;
            Check(popup.IsOpen,"Dock yelpazesi açıldı");
            Call(dock,"CloseFan");
            Check(!popup.IsOpen,"Dock yelpazesi kapandı");
            Check(Math.Abs(dock.OnboardingShelf.Margin.Bottom - 6) < .01, "Mevcut alt kenar boşluğu korunur");
            double oldHeight = dock.Height;
            Click("Alt kenar boşluğu · 24");
            var bounds = DisplayLayout.Bounds(dock); var screen = DisplayLayout.ForWindow(dock);
            Check(settings.DockBottomGap == 24 && dock.OnboardingShelf.Margin.Bottom == 24 && Math.Abs(dock.Height - oldHeight - 18) <= 1 && Math.Abs(bounds.Bottom - screen.Bounds.Bottom) <= 1, "Boşluk anında uygulanır ve Dock fiziksel alt kenara bağlı kalır");
            Click("İkon büyümesi · Kapalı");
            var strip=(StackPanel)typeof(DockWindow).GetField("_icons",Private)!.GetValue(dock)!;
            FrameworkElement[] Slots()=>strip.Children.Cast<FrameworkElement>().ToArray();
            dock.UpdateLayout();
            Call(dock, "Zoom", 20d);
            Check(Slots().Length > 0 && Slots().All(item => item.RenderTransform.Value.IsIdentity), "Büyütme kapalıyken simgeler doğal boyutunda kalır");
            Click("İkon büyümesi · %70");
            Call(dock, "Zoom", 20d);
            Check(Slots().Any(item => item.RenderTransform.Value.M11 > 1), "Büyütme artırıldığında gerçek simgeler büyür");
            var slots=Slots();
            var slotBounds=slots.Select(item=>item.TransformToAncestor(strip).TransformBounds(new Rect(item.RenderSize))).ToArray();
            Check(slotBounds.Zip(slotBounds.Skip(1)).All(pair=>pair.First.Right<=pair.Second.Left+.01),"Büyüyen simgeler örtüşmez");
            Call(dock,"Zoom",20d);
            Check(slots.Select(item=>item.TransformToAncestor(strip).TransformBounds(new Rect(item.RenderSize))).SequenceEqual(slotBounds),
                "Sabit imleçte simgeler kaymaz");
            Call(dock,"Zoom",(object?)null);
            Check(slots.All(item=>item.RenderTransform.Value.IsIdentity) && dock.OnboardingShelf.RenderTransform.Value.IsIdentity,
                "İmleç çıkınca raf doğal boyutuna döner");
            if (benchmark)
            {
                var zoom=typeof(DockWindow).GetMethod("Zoom",Private)!.CreateDelegate<Action<double?>>(dock);
                var icons=(StackPanel)typeof(DockWindow).GetField("_icons",Private)!.GetValue(dock)!;
                zoom(null);
                dock.UpdateLayout();
                double span=icons.ActualWidth;
                for(int round=0;round<4;round++)
                {
                    long start=GC.GetAllocatedBytesForCurrentThread();
                    var clock=Stopwatch.StartNew();
                    for(int i=0;i<480;i++)
                    {
                        zoom(span*Math.Abs((i%240)-120)/120);
                        dock.UpdateLayout();
                    }
                    clock.Stop();
                    long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
                    Console.WriteLine($"Zoom {icons.Children.Count} slots, 480 updates: {clock.Elapsed.TotalMilliseconds:F2} ms, {bytes} B");
                }
                zoom(null);
            }
            Click("Görünme gecikmesi · 300 ms"); Click("Gizlenme gecikmesi · 1 sn");
            Check(settings.DockShowDelayMs == 300 && settings.DockHideDelayMs == 1000, "Görünme ve gizlenme gecikmeleri ayrı kaydedilir");
            void WaitForScan()
            {
                var watch = Stopwatch.StartNew();
                while ((bool)typeof(DockWindow).GetField("_scanning", Private)!.GetValue(dock)!)
                {
                    if (watch.ElapsedMilliseconds > 5000) throw new TimeoutException();
                    Pump(10);
                }
            }
            WaitForScan();
            var tracker = (DockAppTracker)typeof(DockWindow).GetField("_applications", Private)!.GetValue(dock)!;
            string exe = Path.Combine(AppContext.BaseDirectory, "DeskWidgets.Tests.exe");
            var background = new RunningApp(exe, exe, "Dock test background", Array.Empty<IntPtr>());
            tracker.Merge(Array.Empty<RunningApp>(), new[] { background }, new[] { new DockProcess(exe, null) });
            Call(dock, "Refresh");
            WaitForScan();
            bool HasTestEntry() => ((System.Collections.IEnumerable)Call(dock, "Entries")!).Cast<object>().Any(entry =>
                entry.GetType().GetProperty("Running")!.GetValue(entry) is RunningApp running && running.ExePath.Equals(exe, StringComparison.OrdinalIgnoreCase));
            Check(HasTestEntry(), "Penceresiz test uygulaması Dock tarafından tanınır");
            var toggle = Descendants(view).OfType<CheckBox>().Single(); toggle.IsChecked = false; toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!HasTestEntry() && !child.HasExited, "Arka plan simgesi gizlenirken süreç kapatılmaz");
            settings.DockItems.Add(new("Dock test", exe)); Call(dock, "Refresh");
            Check(HasTestEntry(), "Sabitlenen arka plan uygulaması gizlenmez");
            settings.DockItems.Clear(); toggle.IsChecked = true; toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(HasTestEntry(), "Arka plan seçeneği tekrar açılınca simge geri gelir");
            dockTimer.Stop(); settings.DockAutoHide = true;
            Call(dock, "SetHidden", true); Pump(220);
            Click("Alt kenar boşluğu · 40");
            var root = (Grid)typeof(DockWindow).GetField("_root", Private)!.GetValue(dock)!;
            Check(((TranslateTransform)root.RenderTransform).Y >= dock.Height, "Gizli Dock boyut değişince ekranda parça bırakmaz");
            dock.Peek(true); Pump(220);
            Check(((TranslateTransform)root.RenderTransform).Y == 0, "Tur gösterimi gecikmeyi atlayıp Dock'u görünür tutar");
            if (snapshot is not null)
            {
                Directory.CreateDirectory(snapshot); Save(window, Path.Combine(snapshot, "dock-settings.png"));
            }
            buttons.Single(button => Equals(button.Content, "Dock davranışını sıfırla")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(settings.DockMagnification == .45 && settings.DockBottomGap == 6 && settings.DockShowDelayMs == 0 && settings.DockHideDelayMs == 0 && settings.DockShowBackgroundApps, "Sıfırlama yalnızca Dock davranış tercihlerini geri alır");
            Check(changes >= 9, "Ayar değişiklikleri anında bildirilir");
            Call(dock, "SetHidden", true);
            Call(dock, "SetHidden", false);
            Check(((TranslateTransform)root.RenderTransform).Y == 0 && !root.RenderTransform.HasAnimatedProperties, "0 ms seçiminde Dock animasyon beklemez");
            dockTimer.Start();
            using var assistant = new AssistantService(manager);
            settings.StartLook.Glass = 2;
            StartPanel.Configure(manager, new CommandEngine(manager, assistant, () => { }));
            for (int i = 0; i < 3; i++)
            {
                Pump(400);
                var ready = app.Windows.OfType<StartPanel>().Single();
                Check(!ready.IsVisible, "Başlat gizli hazırlandı");
                var clock = Stopwatch.StartNew();
                StartPanel.Toggle();
                double elapsed = clock.Elapsed.TotalMilliseconds;
                Check(ready.IsVisible && ((FrameworkElement)ready.Content).Opacity == 1, $"Başlat beklemeden açıldı ({elapsed:F2} ms, Toggle)");
                Check(ready.IsKeyboardFocusWithin, "Başlat klavye odağını aldı");
                Pump(180);
                Check(Descendants(ready).OfType<Image>().Any(image => image.Stretch == Stretch.Fill && image.Source != null), "Cam efekti hazır");
                StartPanel.Toggle();
                Check(!ready.IsVisible, "Başlat kapandı");
            }
        }
        finally
        {
            window.Close(); dock.Close(); if (!child.HasExited) { child.Kill(); child.WaitForExit(5000); } app.Shutdown();
        }
        var timer = (DispatcherTimer)typeof(DockWindow).GetField("_timer", Private)!.GetValue(dock)!;
        if (timer.IsEnabled) throw new Exception("Dock kapanınca zamanlayıcı durmadı.");
        Console.WriteLine("PASS: Dock kapanınca zamanlayıcı durur");
    }
    private static object? Call(DockWindow dock, string name, params object?[] values) => typeof(DockWindow).GetMethod(name, Private)!.Invoke(dock, values);
    private static void Pump(int ms)
    {
        var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame);
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private static void Save(Window window, string path)
    {
        window.UpdateLayout(); var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(path); encoder.Save(file);
    }
}

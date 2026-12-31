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
            void Check(bool ok, string text) { if (!ok) throw new Exception(text); Console.WriteLine("PASS: " + text); }
            var buttons = Descendants(view).OfType<Button>().ToArray();
            Button Find(string name) => buttons.Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == name);
            void Click(string name) { Find(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(50); }
            Check(Math.Abs(dock.OnboardingShelf.Margin.Bottom - 6) < .01, "Mevcut alt kenar boşluğu korunur");
            double oldHeight = dock.Height;
            Click("Alt kenar boşluğu · 24");
            var bounds = DisplayLayout.Bounds(dock); var screen = DisplayLayout.ForWindow(dock);
            Check(settings.DockBottomGap == 24 && dock.OnboardingShelf.Margin.Bottom == 24 && Math.Abs(dock.Height - oldHeight - 18) <= 1 && Math.Abs(bounds.Bottom - screen.Bounds.Bottom) <= 1, "Boşluk anında uygulanır ve Dock fiziksel alt kenara bağlı kalır");
            Click("İkon büyümesi · Kapalı");
            Call(dock, "Zoom", 20d);
            Check(Descendants(dock).OfType<FrameworkElement>().Where(item => item.LayoutTransform is ScaleTransform).All(item => ((ScaleTransform)item.LayoutTransform).ScaleX == 1), "Büyütme kapalıyken simgeler doğal boyutunda kalır");
            Click("İkon büyümesi · %70");
            Call(dock, "Zoom", 20d);
            Check(Descendants(dock).OfType<FrameworkElement>().Any(item => item.LayoutTransform is ScaleTransform scale && scale.ScaleX > 1), "Büyütme artırıldığında gerçek simgeler büyür");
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
            var dockTimer = (DispatcherTimer)typeof(DockWindow).GetField("_timer", Private)!.GetValue(dock)!;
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

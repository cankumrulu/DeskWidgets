using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Docking;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

internal static class DisplayLayoutTests
{
    public static void Run(Action<string, bool, string> verify)
    {
        foreach (double dpi in new[] { 1, 1.25, 1.5, 2 })
        {
            var work = new Drawing.Rectangle(-2560, -300, 2560, 1400);
            var size = new Drawing.Size((int)(420 * dpi), (int)(180 * dpi));
            var popup = DisplayLayout.PopupPosition(work, size, new Drawing.Point(-4, work.Bottom - 10), above: true);
            verify($"Ekran: negatif konumda önizleme sınırda kalır ({dpi:P0})", work.Contains(popup), "");
            var top = DisplayLayout.PopupPosition(work, size, new Drawing.Point(work.Left, work.Top - 100), above: false);
            verify($"Ekran: panel üst/sol kenardan taşmaz ({dpi:P0})", work.Contains(top) && top.Top == work.Top, "");
        }
        verify("Ekran: kayıp ekran tercihi ana ekrana düşer",
            DisplayLayout.Resolve("missing-monitor-for-test").DeviceName == DisplayLayout.Resolve(null).DeviceName, "");
        var old = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{}")!;
        verify("Ekran: eski ayarlar ana ekranı izler", old.DockMonitor == "" && old.TopBarMonitor == "", "");
    }

    public static void RunWindows()
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { CheckWindows(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    private static void CheckWindows()
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var resource in new[] { "Styles", "Panel", "Menu" })
            application.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{resource}.xaml")
            });
        foreach (var monitor in Forms.Screen.AllScreens)
        {
            var settings = new AppSettings { FirstRunDone = true, TourDone = true, DockItems = new(),
                DockAutoHide = false, DockMonitor = monitor.DeviceName, TopBarMonitor = monitor.DeviceName };
            var manager = new WidgetManager(settings);
            ThemeService.Apply(settings);
            using var assistant = new AssistantService(manager);
            var dock = new DockWindow(manager);
            var bar = new TopBarWindow(manager, assistant, () => { });
            var probe = new Window { Title = "DeskWidgets ekran testi", Width = 240, Height = 160,
                Content = new TextBlock { Text = "Önizleme testi" }, ShowInTaskbar = false };
            try
            {
                dock.Show();
                bar.Show();
                probe.Show();
                Pump();
                var dockBounds = DisplayLayout.Bounds(dock);
                var barBounds = DisplayLayout.Bounds(bar);
                Check(Math.Abs(dockBounds.Bottom - monitor.Bounds.Bottom) <= 1 &&
                    monitor.Bounds.Contains(dockBounds), "Dock seçilen ekranda alt kenarda olmalı.");
                Check(monitor.Bounds.Contains(barBounds), "Üst çubuk seçilen ekranı kullanmalı.");
                var work = DisplayLayout.ForWindow(bar).WorkingArea;
                DisplayLayout.Place(probe, new Drawing.Rectangle(work.Left + 80, work.Top + 100, 240, 160));
                var preview = new DockPreview(new[] { new WindowInteropHelper(probe).Handle },
                    new Drawing.Point(work.Right - 2, work.Bottom - 10));
                try
                {
                    preview.Show();
                    Pump();
                    Check(work.Contains(DisplayLayout.Bounds(preview)), "Önizleme ilgili ekranın çalışma alanına sığmalı.");
                }
                finally { preview.Close(); }
                settings.DockMonitor = "disconnected-test";
                typeof(DockWindow).GetMethod("Place", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(dock, null);
                Pump();
                Check(DisplayLayout.ForWindow(dock).Primary, "Seçilen ekran yoksa Dock ana ekrana geçmeli.");
            }
            finally
            {
                probe.Close();
                bar.Close();
                dock.Close();
            }
            Console.WriteLine($"GEÇTİ  Canlı ekran: {monitor.DeviceName} · Dock, üst çubuk, DWM önizleme ve kayıp ekran.");
        }
        Console.WriteLine($"Fiziksel ekran sayısı: {Forms.Screen.AllScreens.Length}. Diğer DPI/monitör düzenleri geometri testidir.");
        application.Shutdown();
        Dispatcher.CurrentDispatcher.InvokeShutdown();
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

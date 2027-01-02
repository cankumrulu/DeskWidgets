using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Docking;
using DeskWidgets.Widgets.SystemMonitor;

// Opt-in x64 diagnostic. Incremental costs depend on order and shared WPF resources.
internal static class ComponentMemory
{
    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, [Out] long[] counters, int bytes);

    internal static void Run()
    {
        var thread = new Thread(Profile);
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    private static void Profile()
    {
        using var process = Process.GetCurrentProcess();
        long[] counters = new long[12];
        double last = 0;
        void Sample(string label)
        {
            // Only collect in the isolated diagnostic process.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            if (!Environment.Is64BitProcess || !GetProcessMemoryInfo(process.Handle, counters, 96) || counters[10] == 0)
                throw new NotSupportedException("Private working set counter unavailable");
            double current = counters[10] / 1048576d;
            Console.WriteLine(FormattableString.Invariant($"{label},{current:F2},{current-last:F2},{GC.GetTotalMemory(false)/1048576d:F2}"));
            last = current;
        }
        Console.WriteLine("Stage,PrivateMiB,DeltaMiB,ManagedMiB");
        Sample("Runtime");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var theme in new[] { "Styles", "Panel", "Menu" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary
                { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{theme}.xaml") });
        var settings = new AppSettings { FirstRunDone = true };
        var manager = new WidgetManager(settings, _ => { });
        ThemeService.Apply(settings);
        Sample("WPF and themes");
        var host = new Window { Width=320, Height=240, ShowActivated=false, ShowInTaskbar=false,
            WindowStyle=WindowStyle.None, AllowsTransparency=true, Opacity=0 };
        host.Show();
        app.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Sample("First WPF window");
        var retained = new List<FrameworkElement>();
        void Layout(FrameworkElement element, string name)
        {
            retained.Add(element);
            element.Measure(new Size(1280, 640));
            element.Arrange(new Rect(element.DesiredSize));
            Sample(name);
        }
        foreach (var type in new[] { "system", "currency", "nowplaying", "robot" })
        {
            var widget = WidgetRegistry.Find(type)!.Create();
            widget.Config = new WidgetConfig { Type = type };
            Layout(widget, type);
        }
        using var assistant = new AssistantService(manager);
        var bar = new TopBarWindow(manager, assistant, () => { });
        Layout((FrameworkElement)bar.Content, "Top bar layout");
        var dock = new DockWindow(manager);
        Layout((FrameworkElement)dock.Content, "Dock layout");
        using var cpu = new CpuTemperature();
        cpu.Read();
        Sample("CPU temperature");
        var stats = new SystemStats();
        stats.ReadNetwork();
        Sample("Network counters");
        var apps = Task.Run(() => AppIndex.GetAsync()).GetAwaiter().GetResult();
        Sample("App index " + apps.Count);
        FileIndex.Preload().GetAwaiter().GetResult();
        Sample("Packed index");
        var watch = Stopwatch.StartNew();
        var files = FileIndex.GetAsync().GetAwaiter().GetResult();
        Console.Error.WriteLine($"Index ready in {watch.ElapsedMilliseconds} ms");
        Sample("File index " + files.Count);
        GC.KeepAlive(retained);
        GC.KeepAlive(stats);
        host.Close();
        app.Shutdown();
    }
}

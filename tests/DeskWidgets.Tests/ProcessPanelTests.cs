using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;

internal static class ProcessPanelTests
{
    public static void Run()
    {
        var thread = new Thread(Check);
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    private static void Check()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
        foreach (var theme in new[] { "Styles", "Panel", "Menu" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{theme}.xaml") });
        var settings = new AppSettings { AutoSettingsBackup = false };
        ThemeService.Apply(settings);
        var view = new ProcessView(new WidgetManager(settings, _ => throw new Exception("Unexpected save")));
        var window = new Window { Content = view, ShowInTaskbar = false, ShowActivated = false, Width = 640, Height = 500 };
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        T Field<T>(string name) => (T)typeof(ProcessView).GetField(name, flags)!.GetValue(view)!;
        var timer = Field<DispatcherTimer>("_timer");
        var rows = Field<StackPanel>("_rows");
        void Wait(int ms)
        {
            var frame = new DispatcherFrame();
            var stop = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            stop.Tick += (_, _) => frame.Continue = false;
            stop.Start();
            Dispatcher.PushFrame(frame);
            stop.Stop();
        }
        window.Show();
        var mode = typeof(ProcessView).GetNestedType("Mode", BindingFlags.NonPublic)!;
        typeof(ProcessView).GetMethod("SetMode",flags)!.Invoke(view, [Enum.Parse(mode,"All")]);
        Wait(1400);
        var first = rows.Children.OfType<Grid>().ToArray();
        if (!timer.IsEnabled || first.Length == 0) throw new Exception("Missing processes");
        Wait(3300);
        var shared = rows.Children.OfType<Grid>().Intersect(first).Count();
        if (shared == 0 || !Field<TextBlock>("_summary").Text.Contains("DeskWidgets")) throw new Exception("Refresh");
        window.Hide();
        if (timer.IsEnabled) throw new Exception("Hidden refresh");
        Console.WriteLine($"Reused {shared}/{first.Length}, hidden timer off");
        window.Close();
        app.Shutdown();
    }
}

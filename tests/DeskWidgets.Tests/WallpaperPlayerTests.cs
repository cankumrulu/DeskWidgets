using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using DeskWidgets.Tools;

internal static class WallpaperPlayerTests
{
    public static void Run(string path)
    {
        var thread = new Thread(() => Check(path));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    private static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => frame.Continue = false;
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void Check(string path)
    {
        var source = Wallpaper.Resolve(path) ?? throw new ArgumentException(path);
        var window = new Window { Width = 420, Height = 240, ShowActivated = false, ShowInTaskbar = false,
            Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        var desktop = Environment.GetEnvironmentVariable("DW_DESKTOP") == "1";
        if (!desktop) window.Show();
        try
        {
            var type = typeof(Wallpaper).GetNestedType("Surface", BindingFlags.NonPublic)!;
            var screenType = type.GetConstructors().Single().GetParameters()[2].ParameterType;
            var screen = screenType.GetProperty("PrimaryScreen")!.GetValue(null);
            var target = desktop ? ((IntPtr, IntPtr))typeof(Wallpaper).GetNestedType("Host", BindingFlags.NonPublic)!
                .GetMethod("Desktop", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!
                : (new WindowInteropHelper(window).Handle, IntPtr.Zero);
            using var surface = (IDisposable)Activator.CreateInstance(type, target.Item1,
                target.Item2, screen, source, new Action<string>(Console.WriteLine),
                Environment.GetEnvironmentVariable("DW_BENCH") != "legacy")!;
            void Pause(bool value) => type.GetMethod("Update")!.Invoke(surface, [value, true, true, value]);
            Pause(false);
            Pump(2500);
            var gpu = type.GetField("_gpu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(surface) as GpuWallpaper;
            if (desktop)
            {
                var start = gpu?.Frames(false);
                var timer = System.Diagnostics.Stopwatch.StartNew();
                Pump(40000);
                if (gpu != null)
                    Console.WriteLine($"{gpu.Width}x{gpu.Height}: {(gpu.Frames(false)-start)/timer.Elapsed.TotalSeconds:F2} fps, direct={gpu.IsDirect}");
                else Console.WriteLine("WPF " + ((MediaElement)type.GetField("_video", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(surface)!).Position);
                return;
            }
            if (gpu != null)
            {
                Console.WriteLine($"{gpu.Width}x{gpu.Height} pos {gpu.Position}");
                if (Environment.GetEnvironmentVariable("DW_BENCH") == "1")
                {
                    var rendered = gpu.Frames(false);
                    uint? dropped = gpu.IsDirect ? null : gpu.Frames(true);
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    FrameProbe.Measure(Pump);
                    Console.WriteLine($"GPU FPS {(gpu.Frames(false)-rendered)/watch.Elapsed.TotalSeconds:F2}, dropped {(gpu.IsDirect ? "n/a" : gpu.Frames(true)-dropped)}");
                    return;
                }
                Pause(true);
                Pump(400);
                var stopped = gpu.Position;
                Pump(600);
                if (Math.Abs(gpu.Position-stopped) > .1) throw new Exception("GPU pause");
                type.GetField("_hiddenSince", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(surface, Environment.TickCount64 - 11000);
                Pause(true);
                var gpuField = type.GetField("_gpu", BindingFlags.Instance | BindingFlags.NonPublic)!;
                if (gpuField.GetValue(surface) != null) throw new Exception("GPU sleep");
                Pause(false);
                Pump(1700);
                gpu = (GpuWallpaper)gpuField.GetValue(surface)!;
                if (gpu.Position-stopped < .3 || gpu.Width == 0) throw new Exception("GPU resume");
                gpu.Position = gpu.Duration - .5;
                Pump(500);
                Console.WriteLine($"Seek {gpu.Position} / {gpu.Duration}");
                for (int i = 0; i < 60 && gpu.Position > 4; i++) Pump(100);
                Pump(500);
                Console.WriteLine($"Loop {gpu.Position}");
                if (gpu.Position is < .1 or > 4) throw new Exception("GPU loop");
                if (gpu.IsDirect)
                {
                    type.GetMethod("Update")!.Invoke(surface, [true, false, true, false]);
                    Pump(500);
                    if (gpu.IsDirect) throw new Exception("Audio fallback");
                }
                Console.WriteLine("GPU playback, pause, resume and loop OK");
                return;
            }
            if (Environment.GetEnvironmentVariable("DW_BENCH") == "legacy")
            {
                FrameProbe.Measure(Pump);
                return;
            }
            var video = type.GetField("_video", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(surface)
                as MediaElement ?? throw new Exception("Native playback unavailable");
            Console.WriteLine($"{video.NaturalVideoWidth}x{video.NaturalVideoHeight}");
            if (!video.HasVideo || video.Position.TotalSeconds < .3) throw new Exception("Playback");
            Pause(true);
            Pump(400);
            var position = video.Position;
            Pump(600);
            if (Math.Abs((video.Position - position).TotalSeconds) > .1) throw new Exception("Pause");
            Pause(true);
            type.GetField("_hiddenSince", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(surface, Environment.TickCount64 - 11000);
            Pause(true);
            var field = type.GetField("_video", BindingFlags.Instance | BindingFlags.NonPublic)!;
            if (field.GetValue(surface) != null) throw new Exception("Hibernate");
            Pause(false);
            Pump(2100);
            video = (MediaElement)field.GetValue(surface)!;
            if ((video.Position - position).TotalSeconds < .3) throw new Exception("Resume");
            video.Position = video.NaturalDuration.TimeSpan - TimeSpan.FromMilliseconds(500);
            Pump(1800);
            if (video.Position.TotalSeconds is < .1 or > 4) throw new Exception("Loop");
            Console.WriteLine("Playback, pause, resume and loop OK");
        }
        finally { window.Close(); }
    }
}


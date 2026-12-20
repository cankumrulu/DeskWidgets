using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Bir program belirlenen sınırdan çok bellek tutunca bir kez sorar: kapatılsın mı?
/// Hiçbir şeyi kendiliğinden kapatmaz.</summary>
public sealed class MemoryAlerts
{
    private static readonly TimeSpan Quiet = TimeSpan.FromHours(1);
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTime> _asked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Uyarılacak en büyük program ya da null. Anlık sıçramalar sayılmaz (art arda iki ölçüm),
    /// o an kullanılan program sorulmaz, aynı program bir saat içinde yeniden sorulmaz.</summary>
    public ProcessGroup? Check(IReadOnlyList<ProcessGroup> groups, long limit, List<string> ignored, string? foreground, DateTime now)
    {
        var over = groups.Where(g => g.Memory > limit).OrderByDescending(g => g.Memory).ToList();
        var due = over.FirstOrDefault(g => _seen.Contains(g.Exe)
            && !ProcessList.IsKept(ignored, g.Exe)
            && !g.Exe.Equals(foreground, StringComparison.OrdinalIgnoreCase)
            && !(_asked.TryGetValue(g.Exe, out var at) && now - at < Quiet));
        _seen.Clear();
        _seen.UnionWith(over.Select(g => g.Exe));
        if (due is not null) _asked[due.Exe] = now;
        return due;
    }

    public static void Start(WidgetManager manager)
    {
        var alerts = new MemoryAlerts();
        var processes = new ProcessList();
        var reading = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        timer.Tick += async (_, _) =>
        {
            var gigabytes = manager.Settings.MemoryAlertGb;
            if (gigabytes <= 0 || reading) return;
            reading = true;
            try
            {
                long limit = gigabytes * (1L << 30);
                // Ayrıntılı okuma yalnızca sınırı aşabilecek bir program varsa yapılır.
                var groups = await Task.Run(() => AnyOver(limit) ? processes.Read() : new List<ProcessGroup>());
                var due = alerts.Check(groups, limit, manager.Settings.MemoryAlertIgnored, ForegroundExe(), DateTime.Now);
                if (due is not null) Ask(manager, due);
            }
            catch (Exception ex) { Logger.Error("Bellek uyarısı okunamadı", ex); }
            finally { reading = false; }
        };
        timer.Start();
    }

    private static bool AnyOver(long limit)
    {
        var totals = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
            using (process)
                totals[process.ProcessName] = totals.GetValueOrDefault(process.ProcessName) + process.WorkingSet64;
        return totals.Values.Any(total => total > limit);
    }

    private static void Ask(WidgetManager manager, ProcessGroup group) =>
        ToastWindow.Ask("Yüksek bellek kullanımı", $"{group.Name} {ProcessList.Size(group.Memory)} bellek kullanıyor. Kapatılsın mı?",
            ("Kapat", true, () =>
            {
                // Süreç numaraları bu arada değişmiş olabilir: kapatırken yeniden okunur.
                var current = new ProcessList().Read().FirstOrDefault(g => g.Exe.Equals(group.Exe, StringComparison.OrdinalIgnoreCase));
                if (current is not null) ProcessList.Close(current);
            }),
            ("Bir daha sorma", false, () =>
            {
                ProcessList.Keep(manager.Settings.MemoryAlertIgnored, group.Exe, true);
                manager.Save();
            }));

    private static string? ForegroundExe()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var id);
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.MainModule?.FileName;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException or InvalidOperationException) { return null; }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}

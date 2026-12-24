using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using DeskWidgets.Tools;

namespace DeskWidgets.Docking;

internal sealed record DockAppProcess(int Id, DateTime Started, string ExePath);

internal static class DockAppLifetime
{
    internal static bool CanExit(RunningApp app) => DockAppTracker.CanTrack(app.ExePath);

    internal static List<DockAppProcess> Find(RunningApp app)
    {
        var result = new List<DockAppProcess>();
        if (!CanExit(app)) return result;
        using var current = Process.GetCurrentProcess();
        int session = current.SessionId;
        string name = Path.GetFileNameWithoutExtension(app.ExePath);
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                try
                {
                    if (process.Id == Environment.ProcessId || process.SessionId != session ||
                        !RunningApps.ExePath(process.Id).Equals(app.ExePath, StringComparison.OrdinalIgnoreCase))
                        continue;
                    result.Add(new DockAppProcess(process.Id, process.StartTime, app.ExePath));
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
                {
                    // Liste okunurken kapanan veya erişilemeyen süreçler atlanır.
                }
            }
        }
        return result;
    }

    internal static async Task<List<DockAppProcess>> RequestCloseAsync(RunningApp app)
    {
        var processes = await Task.Run(() => Find(app));
        if (processes.Count == 0) return processes;
        var ids = processes.Select(process => process.Id).ToHashSet();
        foreach (var window in app.Windows)
        {
            GetWindowThreadProcessId(window, out int processId);
            if (ids.Contains(processId)) WindowArranger.Close(window);
        }
        // Normal kapanışın kayıt/onay pencerelerini göstermesine ve süreçlerin çıkmasına zaman ver.
        await Task.Delay(1200);
        return await Task.Run(() => Find(app));
    }

    internal static bool Terminate(DockAppProcess target)
    {
        if (!DockAppTracker.CanTrack(target.ExePath) || target.Id == Environment.ProcessId) return false;
        try
        {
            using var process = Process.GetProcessById(target.Id);
            using var current = Process.GetCurrentProcess();
            if (process.StartTime != target.Started || process.SessionId != current.SessionId ||
                !RunningApps.ExePath(target.Id).Equals(target.ExePath, StringComparison.OrdinalIgnoreCase))
                return false;
            process.Kill(entireProcessTree: true);
            return process.WaitForExit(3000);
        }
        catch (ArgumentException)
        {
            return true; // Süreç, kullanıcı onay verirken kapanmış.
        }
        catch (InvalidOperationException)
        {
            return true;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
}

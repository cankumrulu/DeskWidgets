using System.Runtime.InteropServices;
using System.Text;

namespace DeskWidgets.Core;

/// <summary>Öndeki pencere bütün ekranı kaplıyor mu (oyun, tam ekran video, sunum)?</summary>
public static class FullscreenDetector
{
    public static bool IsFullscreenAppActive(bool primaryOnly = false, string? monitorDeviceName = null)
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero || window == GetShellWindow()) return false;

        // Masaüstü ve görev çubuğu tam ekran sayılmaz.
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;

        GetWindowThreadProcessId(window, out var processId);
        if (processId == Environment.ProcessId) return false;
        if (monitorDeviceName is not null &&
            !System.Windows.Forms.Screen.FromHandle(window).DeviceName.Equals(monitorDeviceName, StringComparison.OrdinalIgnoreCase))
            return false;

        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetWindowRect(window, out var rect) || !GetMonitorInfo(MonitorFromWindow(window, 2), ref monitor))
            return false;

        const uint primaryMonitor = 1;
        if (primaryOnly && (monitor.Flags & primaryMonitor) == 0) return false;

        // Ekranı kaplamış (maximize) normal pencereler görev çubuğunu açıkta bırakır.
        var screen = monitor.Monitor;
        return rect.Left <= screen.Left && rect.Top <= screen.Top &&
               rect.Right >= screen.Right && rect.Bottom >= screen.Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}

using System.Runtime.InteropServices;
using System.Text;

namespace DeskWidgets.Core;

/// <summary>Öndeki pencere bütün ekranı kaplıyor mu (oyun, tam ekran video, sunum)?</summary>
public static class FullscreenDetector
{
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    // A dialog can take focus while its maximized owner still hides the desktop.
    // Keep one candidate per target, never trust an old HWND without rechecking it.
    internal static bool Covered(ref IntPtr candidate, System.Drawing.Rectangle area, IntPtr widget = default)
    {
        var front = GetForegroundWindow();
        if (Covers(front, area, widget)) candidate = front;
        else if (candidate == front || !Covers(candidate, area, widget)) candidate = IntPtr.Zero;
        return candidate != IntPtr.Zero;
    }

    private static bool Covers(IntPtr hwnd, System.Drawing.Rectangle area, IntPtr widget)
    {
        if (hwnd == IntPtr.Zero || !IsZoomed(hwnd) || IsIconic(hwnd) || !IsWindowVisible(hwnd)
            || (GetWindowLongW(hwnd, -20) & 0x80000) != 0) return false;
        GetWindowThreadProcessId(hwnd, out int pid);
        if (pid == Environment.ProcessId || !GetWindowRect(hwnd, out var outer)
            || outer.Left > area.Left || outer.Top > area.Top || outer.Right < area.Right || outer.Bottom < area.Bottom
            || DwmGetWindowAttribute(hwnd, 14 /* DWMWA_CLOAKED */, out var cloaked, sizeof(int)) != 0 || cloaked != 0)
            return false;
        if (widget == IntPtr.Zero) return true;
        // A widget raised above the cached window must continue to update.
        bool above = false;
        EnumWindows((other, _) => { above = other == hwnd; return !above && other != widget; }, IntPtr.Zero);
        return above;
    }

    private delegate bool EnumProc(IntPtr hwnd, IntPtr state);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr state);

    internal static bool CoversWidget(System.Windows.Window window, ref IntPtr candidate)
    {
        if (window.Topmost) return false;
        var widget = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        return GetWindowRect(widget, out var inner) && Covered(ref candidate,
            System.Drawing.Rectangle.FromLTRB(inner.Left, inner.Top, inner.Right, inner.Bottom), widget);
    }

    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr window, int index);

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

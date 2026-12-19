using System.Runtime.InteropServices;

namespace DeskWidgets.Tools;

public enum WindowPlace { LeftHalf, RightHalf, Center }

/// <summary>Başka uygulamaların pencerelerini yerleştirir, küçültür ya da kapatır.</summary>
public static class WindowArranger
{
    private const int SwMaximize = 3, SwMinimize = 6, SwRestore = 9;

    public static void Maximize(IntPtr window) => Activate(window, SwMaximize);
    public static void Minimize(IntPtr window) => ShowWindow(window, SwMinimize);

    /// <summary>Kapatma isteği gönderir; uygulama kaydedilmemiş iş için yine sorabilir.</summary>
    public static void Close(IntPtr window) => PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);

    public static void Place(IntPtr window, WindowPlace place)
    {
        Activate(window, SwRestore);

        var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref monitor) || !GetWindowRect(window, out var outer)) return;
        var area = monitor.Work;
        int areaWidth = area.Right - area.Left, areaHeight = area.Bottom - area.Top;

        // Windows pencerelerinin görünmez kenarları var; görünen çerçeveye göre hizala.
        var visible = outer;
        if (DwmGetWindowAttribute(window, 9, out var frame, Marshal.SizeOf<Rect>()) == 0) visible = frame;
        int left = visible.Left - outer.Left, top = visible.Top - outer.Top;
        int right = outer.Right - visible.Right, bottom = outer.Bottom - visible.Bottom;

        var (x, y, width, height) = place switch
        {
            WindowPlace.LeftHalf => (area.Left, area.Top, areaWidth / 2, areaHeight),
            WindowPlace.RightHalf => (area.Left + areaWidth / 2, area.Top, areaWidth - areaWidth / 2, areaHeight),
            _ => (area.Left + areaWidth / 6, area.Top + areaHeight / 10, areaWidth * 2 / 3, areaHeight * 4 / 5),
        };
        SetWindowPos(window, IntPtr.Zero, x - left, y - top, width + left + right, height + top + bottom, 0x0004);
    }

    private static void Activate(IntPtr window, int command)
    {
        ShowWindow(window, command);
        SetForegroundWindow(window);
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

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect value, int size);
}

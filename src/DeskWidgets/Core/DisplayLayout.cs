using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

internal static class DisplayLayout
{
    public static Forms.Screen Resolve(string? deviceName) =>
        Forms.Screen.AllScreens.FirstOrDefault(screen => screen.DeviceName.Equals(deviceName, StringComparison.OrdinalIgnoreCase))
        ?? Forms.Screen.PrimaryScreen ?? Forms.Screen.AllScreens[0];

    public static Forms.Screen ForWindow(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        return handle == IntPtr.Zero ? Resolve(null) : Forms.Screen.FromHandle(handle);
    }

    public static Drawing.Rectangle Bounds(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        return handle != IntPtr.Zero && GetWindowRect(handle, out var rect)
            ? Drawing.Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom)
            : Drawing.Rectangle.Empty;
    }

    /// <summary>Ölçek uygulama açıkken değişti ama pencere eski DPI'da kaldı mı?</summary>
    public static bool StaleDpi(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero || !window.IsVisible) return false;
        return GetDpiForMonitor(MonitorFromWindow(handle, 2 /* en yakın */), 0 /* etkin */, out uint x, out _) == 0
            && x != GetDpiForWindow(handle);
    }

    public static Rect WorkArea(Window window)
    {
        var work = ForWindow(window).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(window);
        var bounds = Bounds(window);
        return new Rect(window.Left + (work.Left - bounds.Left) / dpi.DpiScaleX,
            window.Top + (work.Top - bounds.Top) / dpi.DpiScaleY,
            work.Width / dpi.DpiScaleX, work.Height / dpi.DpiScaleY);
    }

    public static void Place(Window window, Drawing.Rectangle box, bool resize = false)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var current = Bounds(window);
        if (current.Location == box.Location && (!resize || current.Size == box.Size)) return;
        const uint noSize = 0x0001, noZOrder = 0x0004, noActivate = 0x0010;
        SetWindowPos(handle, IntPtr.Zero, box.X, box.Y, box.Width, box.Height,
            noZOrder | noActivate | (resize ? 0 : noSize));
    }

    internal static Drawing.Rectangle PopupPosition(Drawing.Rectangle work, Drawing.Size size, Drawing.Point anchor, bool above)
    {
        int width = Math.Max(1, size.Width), height = Math.Max(1, size.Height);
        return new Drawing.Rectangle(
            Math.Clamp(anchor.X - width / 2, work.Left, Math.Max(work.Left, work.Right - width)),
            Math.Clamp(above ? anchor.Y - height : anchor.Y, work.Top, Math.Max(work.Top, work.Bottom - height)),
            width, height);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}

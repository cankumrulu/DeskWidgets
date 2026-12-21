using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DeskWidgets.Docking;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

internal static class OnboardingTargetResolver
{
    public static T? Find<T>() where T : Window =>
        Application.Current.Windows.OfType<T>().FirstOrDefault(window => window.IsVisible && window.WindowState != WindowState.Minimized);

    public static Rect? Resolve(string key) => key switch
    {
        "bar" => Bounds(Find<TopBarWindow>()),
        "dock" => Bounds(Find<DockWindow>()?.OnboardingShelf),
        "widget" => Bounds(Find<WidgetWindow>()?.Widget),
        "tray" => NotificationBounds(),
        _ when key.StartsWith("bar:", StringComparison.Ordinal) => Bounds(Find<TopBarWindow>()?.OnboardingElement(key[4..])),
        _ => null,
    };

    public static Rect? Bounds(FrameworkElement? element)
    {
        if (element is not { IsVisible: true, ActualWidth: > 1, ActualHeight: > 1 } ||
            PresentationSource.FromVisual(element) is null) return null;
        return new Rect(element.PointToScreen(new Point()), element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight)));
    }

    public static Drawing.Rectangle Pixels(Rect rect) => Drawing.Rectangle.FromLTRB(
        (int)Math.Floor(rect.Left), (int)Math.Floor(rect.Top), (int)Math.Ceiling(rect.Right), (int)Math.Ceiling(rect.Bottom));

    public static Forms.Screen ScreenFor(Rect? target) => target is { } rect
        ? Forms.Screen.FromRectangle(Pixels(rect))
        : Forms.Screen.FromPoint(Forms.Cursor.Position);

    public static void Place(Window window, Drawing.Rectangle box, bool resize = false, bool raise = false)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        const uint noSize = 0x0001, noZOrder = 0x0004, noActivate = 0x0010;
        SetWindowPos(hwnd, raise ? new IntPtr(-1) : IntPtr.Zero, box.Left, box.Top, box.Width, box.Height,
            noActivate | (resize ? 0 : noSize) | (raise ? 0 : noZOrder));
    }

    internal static Drawing.Rectangle CardPosition(Drawing.Rectangle work, Drawing.Size size, Drawing.Rectangle? focus, int gap)
    {
        var target = focus ?? Drawing.Rectangle.Empty;
        int maxLeft = Math.Max(work.Left, work.Right - size.Width);
        int maxTop = Math.Max(work.Top, work.Bottom - size.Height);
        int x = work.Left + (work.Width - size.Width) / 2;
        int y = work.Top + (work.Height - size.Height) / 2;
        if (focus is not null)
        {
            if (target.Right + gap + size.Width <= work.Right)
            {
                x = target.Right + gap;
                y = target.Top + (target.Height - size.Height) / 2;
            }
            else if (target.Left - gap - size.Width >= work.Left)
            {
                x = target.Left - gap - size.Width;
                y = target.Top + (target.Height - size.Height) / 2;
            }
            else y = target.Bottom + gap + size.Height <= work.Bottom ? target.Bottom + gap : target.Top - gap - size.Height;
        }
        return new Drawing.Rectangle(Math.Clamp(x, work.Left, maxLeft), Math.Clamp(y, work.Top, maxTop), size.Width, size.Height);
    }

    private static Rect? NotificationBounds()
    {
        var taskbar = FindWindow("Shell_TrayWnd", null);
        var area = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (taskbar == IntPtr.Zero || area == IntPtr.Zero || !IsWindowVisible(area) ||
            !GetWindowRect(area, out var box) || box.Right <= box.Left || box.Bottom <= box.Top) return null;
        var rect = new Rect(new Point(box.Left, box.Top), new Point(box.Right, box.Bottom));
        return ScreenFor(rect).Bounds.IntersectsWith(Pixels(rect)) ? rect : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BoundsRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string name, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr child, string name, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out BoundsRect bounds);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
}

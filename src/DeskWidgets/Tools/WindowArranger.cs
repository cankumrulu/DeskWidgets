using System.Runtime.InteropServices;
using System.Text;
using DeskWidgets.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Tools;

public enum WindowPlace { LeftHalf, RightHalf, Center, TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>Başka uygulamaların pencerelerini yerleştirir, küçültür ya da kapatır.</summary>
public static class WindowArranger
{
    private const int SwMaximize = 3, SwMinimize = 6, SwRestore = 9;

    public static void Maximize(IntPtr window) => Activate(window, SwMaximize);
    public static void Minimize(IntPtr window) => ShowWindow(window, SwMinimize);

    /// <summary>Kapatma isteği gönderir; uygulama kaydedilmemiş iş için yine sorabilir.</summary>
    public static void Close(IntPtr window) => PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);

    /// <summary>Kısayollar için: öndeki pencere masaüstü, görev çubuğu ya da DeskWidgets değilse işlem uygulanır.</summary>
    public static void OnForeground(Action<IntPtr> action)
    {
        var window = GetForegroundWindow();
        GetWindowThreadProcessId(window, out var process);
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        if (window != IntPtr.Zero && process != Environment.ProcessId &&
            name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"))
            action(window);
    }

    public static void Place(IntPtr window, WindowPlace place)
    {
        Activate(window, SwRestore);
        var area = Forms.Screen.FromHandle(window).WorkingArea;
        if (!Frame(window, out var visible, out var border)) return;
        var target = Target(area, place);
        // Boyutu sabit pencereler zorla büyütülmez; yalnızca istenen yere taşınır.
        if ((GetWindowLong(window, -16) & 0x40000) == 0) target = Keep(area, place, visible.Size);
        Move(window, target, border);
    }

    /// <summary>Pencereyi sıradaki ekrana, aynı oranlı konum ve boyutla taşır.</summary>
    public static void NextMonitor(IntPtr window)
    {
        var screens = Forms.Screen.AllScreens;
        if (screens.Length < 2) return;
        var from = Forms.Screen.FromHandle(window);
        var to = screens[(Array.FindIndex(screens, s => s.DeviceName == from.DeviceName) + 1) % screens.Length];
        bool maximized = IsZoomed(window);
        Activate(window, SwRestore);
        if (!Frame(window, out var visible, out var border)) return;
        var target = Map(visible, from.WorkingArea, to.WorkingArea);
        // Farklı ölçekli ekrana geçince pencere kendini yeniden boyutlandırır; ikinci taşıma bunu düzeltir.
        if (Move(window, target, border) && Frame(window, out _, out border)) Move(window, target, border);
        if (maximized) Maximize(window);
    }

    internal static Drawing.Rectangle Target(Drawing.Rectangle area, WindowPlace place)
    {
        int width = area.Width / 2, height = area.Height / 2;
        int midX = area.Left + width, midY = area.Top + height;
        int restX = area.Width - width, restY = area.Height - height;
        return place switch
        {
            WindowPlace.LeftHalf => new(area.Left, area.Top, width, area.Height),
            WindowPlace.RightHalf => new(midX, area.Top, restX, area.Height),
            WindowPlace.TopLeft => new(area.Left, area.Top, width, height),
            WindowPlace.TopRight => new(midX, area.Top, restX, height),
            WindowPlace.BottomLeft => new(area.Left, midY, width, restY),
            WindowPlace.BottomRight => new(midX, midY, restX, restY),
            _ => new(area.Left + area.Width / 6, area.Top + area.Height / 10, area.Width * 2 / 3, area.Height * 4 / 5),
        };
    }

    /// <summary>Boyutu değiştirmeden hedef bölgenin dış kenarına (ortalamada merkeze) yerleştirir.</summary>
    internal static Drawing.Rectangle Keep(Drawing.Rectangle area, WindowPlace place, Drawing.Size size)
    {
        int x = place switch
        {
            WindowPlace.Center => area.Left + (area.Width - size.Width) / 2,
            WindowPlace.RightHalf or WindowPlace.TopRight or WindowPlace.BottomRight => area.Right - size.Width,
            _ => area.Left,
        };
        int y = place switch
        {
            WindowPlace.TopLeft or WindowPlace.TopRight => area.Top,
            WindowPlace.BottomLeft or WindowPlace.BottomRight => area.Bottom - size.Height,
            _ => area.Top + (area.Height - size.Height) / 2,
        };
        return new(Math.Max(area.Left, x), Math.Max(area.Top, y), size.Width, size.Height);
    }

    internal static Drawing.Rectangle Map(Drawing.Rectangle window, Drawing.Rectangle from, Drawing.Rectangle to)
    {
        double sx = (double)to.Width / from.Width, sy = (double)to.Height / from.Height;
        int width = Math.Min(to.Width, (int)Math.Round(window.Width * sx));
        int height = Math.Min(to.Height, (int)Math.Round(window.Height * sy));
        return new(Math.Clamp(to.Left + (int)Math.Round((window.Left - from.Left) * sx), to.Left, to.Right - width),
            Math.Clamp(to.Top + (int)Math.Round((window.Top - from.Top) * sy), to.Top, to.Bottom - height), width, height);
    }

    // Windows pencerelerinin görünmez kenarları var; görünen çerçeveye göre hizala.
    private static bool Frame(IntPtr window, out Drawing.Rectangle visible, out (int Left, int Top, int Right, int Bottom) border)
    {
        visible = default;
        border = default;
        if (!GetWindowRect(window, out var outer)) return false;
        if (DwmGetWindowAttribute(window, 9, out var frame, Marshal.SizeOf<Rect>()) != 0) frame = outer;
        visible = Drawing.Rectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);
        border = (frame.Left - outer.Left, frame.Top - outer.Top, outer.Right - frame.Right, outer.Bottom - frame.Bottom);
        return true;
    }

    private static bool Move(IntPtr window, Drawing.Rectangle to, (int Left, int Top, int Right, int Bottom) border)
    {
        bool moved = SetWindowPos(window, IntPtr.Zero, to.X - border.Left, to.Y - border.Top,
            to.Width + border.Left + border.Right, to.Height + border.Top + border.Bottom, 0x0004);
        // Yönetici olarak çalışan pencereleri Windows değiştirmeye izin vermez.
        if (!moved) ToastWindow.Show(L.T("Pencere taşınamadı"), L.T("Bu pencere yönetici olarak çalışıyor olabilir."));
        return moved;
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

    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect value, int size);
}

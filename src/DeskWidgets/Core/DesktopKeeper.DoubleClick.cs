using System.Runtime.InteropServices;

namespace DeskWidgets.Core;

/// <summary>
/// Masaüstünün boş yerine çift tıklamayı yakalar. Fare kancası yerine ham giriş kullanılır: ileti sonradan gelir,
/// DeskWidgets meşgulken bile imleç takılmaz.
/// </summary>
public static partial class DesktopKeeper
{
    private static uint _lastClick;
    private static Point _lastPoint;

    public static void OnEmptyDoubleClick(Action action)
    {
        if (_marker is null) return;
        var mouse = new[] { new RawDevice { Page = 1, Usage = 2, Flags = 0x100 /* arka planda da */, Target = _marker.Handle } };
        if (!RegisterRawInputDevices(mouse, 1, Marshal.SizeOf<RawDevice>()))
        {
            Logger.Error("Masaüstü çift tıklaması dinlenemiyor");
            return;
        }
        _marker.AddHook((IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (message == 0x00FF && LeftDown(lParam) && SecondClick() && IsEmptyDesktop(_lastPoint))
                action();
            return IntPtr.Zero;
        });
    }

    private static bool LeftDown(IntPtr input)
    {
        // RAWINPUT: başlık (8 bayt + 2 işaretçi), ardından RAWMOUSE; düğme bayrakları 4. bayttadır.
        int header = 8 + 2 * IntPtr.Size, size = header + 24;
        var buffer = new byte[size];
        return GetRawInputData(input, 0x10000003, buffer, ref size, header) > 0 &&
            BitConverter.ToInt32(buffer, 0) == 0 && (BitConverter.ToUInt16(buffer, header + 4) & 1) != 0;
    }

    private static bool SecondClick()
    {
        GetCursorPos(out var point);
        uint now = (uint)Environment.TickCount;
        bool second = IsDoubleClick(now - _lastClick, point.X - _lastPoint.X, point.Y - _lastPoint.Y,
            GetDoubleClickTime(), GetSystemMetrics(36), GetSystemMetrics(37));
        // Üçüncü tıklama yeni bir çiftin başlangıcı sayılır.
        _lastClick = second ? 0 : now;
        _lastPoint = point;
        return second;
    }

    internal static bool IsDoubleClick(uint elapsed, int dx, int dy, uint time, int width, int height) =>
        elapsed <= time && Math.Abs(dx) <= width && Math.Abs(dy) <= height;

    private static bool IsEmptyDesktop(Point point)
    {
        var window = WindowFromPoint(point);
        if (window == IntPtr.Zero || !IsDesktop(GetAncestor(window, 2 /* en üstteki */))) return false;
        var icons = Icons();
        if (window != icons) return true;
        // İlk tıklama simgeyi seçer, boşluğa tıklamak seçimi kaldırır.
        return SendMessageTimeout(icons, 0x1032 /* LVM_GETSELECTEDCOUNT */, IntPtr.Zero, IntPtr.Zero, 2, 100, out var selected) != IntPtr.Zero
            && selected == IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RawDevice { public ushort Page, Usage; public int Flags; public IntPtr Target; }

    [DllImport("user32.dll")] private static extern bool RegisterRawInputDevices(RawDevice[] devices, int count, int size);
    [DllImport("user32.dll")] private static extern int GetRawInputData(IntPtr input, uint command, byte[] data, ref int size, int headerSize);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, int flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr wParam, IntPtr lParam, int flags, int timeout, out IntPtr result);
}

using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DeskWidgets.Core;

/// <summary>
/// Win+D (masaüstünü göster) widget'ları küçültmez, masaüstünü onların önüne çıkarır. Bu sırada widget'lar geçici
/// olarak üste alınır; başka bir pencereye geçilince yeniden bütün pencerelerin arkasına, masaüstünün üstüne döner.
/// </summary>
public static partial class DesktopKeeper
{
    private const int Above = 3; // GW_HWNDPREV
    private static readonly DispatcherTimer Timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private static DateTime _settleUntil;

    // Görünmeyen işaret penceresi: normalde masaüstünün üstündedir, masaüstü öne çıkarılınca altında kalır.
    private static HwndSource? _marker;

    public static void Start()
    {
        const int popup = unchecked((int)0x80000000), visible = 0x10000000, toolWindow = 0x80, noActivate = 0x08000000;
        _marker = new HwndSource(new HwndSourceParameters("DeskWidgets masaüstü işareti")
        {
            WindowStyle = popup | visible, ExtendedWindowStyle = toolWindow | noActivate,
            PositionX = -32000, PositionY = -32000, Width = 0, Height = 0,
        });
        Timer.Tick += (_, _) => Check();
        Timer.Start();
    }

    /// <summary>Her turda olması gereken düzeni denetler; Windows pencereleri yeniden dizerse kendini düzeltir.</summary>
    private static void Check()
    {
        var desktop = Desktop();
        if (desktop == IntPtr.Zero || _marker is null) return;
        var windows = Application.Current.Windows.OfType<WidgetWindow>()
            .Select(w => (w.Config.Topmost, Handle: new WindowInteropHelper(w).Handle)).Where(w => w.Handle != IntPtr.Zero).ToList();
        var raised = IsAbove(desktop, _marker.Handle);

        // Öndeki sıradan pencere (masaüstü, üst çubuk, dock ya da widget değil).
        var front = GetForegroundWindow();
        if (front != IntPtr.Zero && (IsDesktop(front) || IsTopmost(front) || windows.Any(w => w.Handle == front))) front = IntPtr.Zero;
        // Masaüstü gösterilirken açılan (ya da geri gelen) pencere varsa widget'lar onun üstünde durmamalı.
        var lift = raised && !(front != IntPtr.Zero && IsAbove(front, desktop));
        if (lift) _settleUntil = DateTime.UtcNow.AddSeconds(2);

        // "Her zaman üstte" seçili widget'lar zaten üsttedir.
        foreach (var (_, handle) in windows.Where(w => !w.Topmost))
        {
            if (lift)
            {
                if (!IsTopmost(handle)) Place(handle, new IntPtr(-1)); // HWND_TOPMOST
                continue;
            }
            // Geri dönüşte Explorer pencereleri bir süre daha dizer; o arada öndeki pencerenin üstünde kalan da indirilir.
            var settling = DateTime.UtcNow < _settleUntil;
            if (!IsTopmost(handle) && !(settling && front != IntPtr.Zero && IsAbove(handle, front))) continue;
            Place(handle, new IntPtr(-2)); // HWND_NOTOPMOST
            // Masaüstü inmişse en arkaya (hemen üstüne), henüz inmediyse öndeki pencerenin arkasına.
            if (raised && front != IntPtr.Zero && Place(handle, front)) continue;
            // Windows bazı pencerelerin (başka programların görünmez klavye girişi pencereleri) arkasına yerleştirmeyi
            // sessizce reddeder; masaüstünden yukarı doğru, kabul edilen ilk yere konur.
            for (var after = GetWindow(desktop, Above); after != IntPtr.Zero; after = GetWindow(after, Above))
                if (after != handle && !IsTopmost(after) && Place(handle, after)) break;
        }
    }

    private static bool IsTopmost(IntPtr window) => (GetWindowLong(window, -20) & 0x8) != 0;

    /// <summary>Masaüstü simgelerini gösterir ya da gizler; durum gerçekten değiştiyse true.</summary>
    public static bool ShowIcons(bool show)
    {
        var icons = Icons();
        if (icons == IntPtr.Zero || IsWindowVisible(icons) == show) return false;
        ShowWindow(icons, show ? 5 : 0);
        return true;
    }

    private static IntPtr Icons() =>
        FindWindowEx(FindWindowEx(Desktop(), IntPtr.Zero, "SHELLDLL_DefView", null), IntPtr.Zero, "SysListView32", null);

    private static bool Place(IntPtr window, IntPtr after) =>
        SetWindowPos(window, after, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); // boyut, yer, odak değişmez; görünmez sahip pencere de birlikte taşınır

    private static bool IsAbove(IntPtr upper, IntPtr lower)
    {
        for (var window = GetWindow(lower, Above); window != IntPtr.Zero; window = GetWindow(window, Above))
            if (window == upper) return true;
        return false;
    }

    private static bool IsDesktop(IntPtr window)
    {
        var name = new StringBuilder(32);
        GetClassName(window, name, name.Capacity);
        return name.ToString() is "Progman" or "WorkerW";
    }

    /// <summary>Masaüstü simgelerini taşıyan pencere.</summary>
    private static IntPtr Desktop()
    {
        var progman = FindWindow("Progman", null);
        if (FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return progman;
        for (var worker = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "WorkerW", null); worker != IntPtr.Zero; worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null))
            if (FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return worker;
        return progman;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
}

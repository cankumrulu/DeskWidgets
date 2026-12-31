using System.Runtime.InteropServices;
using System.Text;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Öndeki herhangi bir pencereyi "her zaman üstte" yapar ya da bunu kaldırır.</summary>
public static class WindowPinner
{
    private const int GwlExStyle = -20;
    private const int WsExTopmost = 0x8;
    private const uint SwpNoSizeNoMoveNoActivate = 0x0001 | 0x0002 | 0x0010;

    public static void ToggleForeground() => Toggle(GetForegroundWindow());

    public static void Toggle(IntPtr window)
    {
        GetWindowThreadProcessId(window, out var processId);
        if (window == IntPtr.Zero || window == GetShellWindow() || processId == Environment.ProcessId) return;

        bool pin = (GetWindowLong(window, GwlExStyle) & WsExTopmost) == 0;
        var title = new StringBuilder(80);
        GetWindowText(window, title, title.Capacity);

        // Yönetici olarak çalışan pencereleri Windows değiştirmeye izin vermez.
        if (!SetWindowPos(window, new IntPtr(pin ? -1 : -2), 0, 0, 0, 0, SwpNoSizeNoMoveNoActivate))
            ToastWindow.Show(L.T("Sabitlenemedi"), L.T("Bu pencere yönetici olarak çalışıyor olabilir."));
        else
            ToastWindow.Show(pin ? L.T("📌 Pencere üstte sabitlendi") : L.T("Sabitleme kaldırıldı"), title.ToString());
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
}

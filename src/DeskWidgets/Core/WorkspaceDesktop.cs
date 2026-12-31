using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using DeskWidgets.Docking;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

/// <summary>Windows 10-compatible window APIs, in physical pixels under the existing per-monitor DPI manifest.</summary>
internal sealed class WorkspaceDesktop : IWorkspaceDesktop
{
    public IReadOnlyList<WorkspaceDisplay> ReadDisplays() => Forms.Screen.AllScreens
        .Select(screen => new WorkspaceDisplay(screen.DeviceName, screen.Bounds, screen.WorkingArea, screen.Primary)).ToArray();

    public IReadOnlyList<WorkspaceCandidate> ReadWindows()
    {
        var result = new List<WorkspaceCandidate>();
        foreach (var app in RunningApps.Read())
        {
            string target = WorkspaceService.ValidTarget(app.Key) ? app.Key : app.ExePath;
            if (!WorkspaceService.ValidTarget(target) || target.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) continue;
            // RunningApps uses the window title as a display-name fallback for frame-hosted UWP apps.
            // Use the package identity instead: titles may contain private document names.
            string appName = PersistentAppName(app, target);
            int slot = 0;
            foreach (var handle in app.Windows.OrderBy(window => window.ToInt64()))
            {
                if (ReadWindow(handle, target, appName, slot++) is { } candidate) result.Add(candidate);
            }
        }
        return AssignSlots(result);
    }

    internal static IReadOnlyList<WorkspaceCandidate> AssignSlots(IEnumerable<WorkspaceCandidate> windows) => windows
        .GroupBy(window => window.Target, StringComparer.OrdinalIgnoreCase)
        .SelectMany(group => group.OrderBy(window => window.Handle.ToInt64()).Select((window, slot) => window with { Slot = slot })).ToArray();

    internal static string PersistentAppName(RunningApp app, string target) =>
        string.IsNullOrEmpty(app.ExePath) || app.ExePath.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)
            ? target.Split('!')[0].Split('_')[0] : app.Name;

    internal WorkspaceCandidate? ReadWindow(IntPtr handle, string target, string appName, int slot)
    {
        if (!IsWindow(handle)) return null;
        GetWindowThreadProcessId(handle, out int process);
        var placement = Placement.Create();
        if (process == 0 || !GetWindowPlacement(handle, ref placement)) return null;
        var screen = Forms.Screen.FromHandle(handle);
        var display = new WorkspaceDisplay(screen.DeviceName, screen.Bounds, screen.WorkingArea, screen.Primary);
        bool toolWindow = (GetWindowLong(handle, -20) & 0x80) != 0;
        var normal = ToScreen(placement.Normal.Rectangle, display, toolWindow);
        if (normal.Width <= 0 || normal.Height <= 0) return null;
        var caption = new StringBuilder(256); GetWindowText(handle, caption, caption.Capacity);
        var windowClass = new StringBuilder(256); GetClassName(handle, windowClass, windowClass.Capacity);
        return new(handle, process, target, appName, windowClass.ToString(), slot, caption.ToString(), screen.DeviceName,
            normal, placement.Show == 3);
    }

    public void Launch(string target)
    {
        if (!WorkspaceService.ValidTarget(target)) throw new InvalidDataException();
        ProcessStartInfo info;
        if (Path.IsPathFullyQualified(target))
        {
            if (!File.Exists(target)) throw new FileNotFoundException();
            info = new ProcessStartInfo(target) { UseShellExecute = true };
        }
        else info = new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { "shell:AppsFolder\\" + target } };
        Process.Start(info)?.Dispose();
    }

    public bool Place(WorkspaceCandidate window, WorkspaceDisplay display, Rectangle bounds, bool maximized)
    {
        if (!IsWindow(window.Handle)) return false;
        GetWindowThreadProcessId(window.Handle, out int process);
        if (process != window.ProcessId) return false; // A closed window handle may have been reused.
        var placement = Placement.Create();
        if (!GetWindowPlacement(window.Handle, ref placement)) return false;
        bool toolWindow = (GetWindowLong(window.Handle, -20) & 0x80) != 0;
        placement.Normal = new NativeRect(ToWorkspace(bounds, display, toolWindow));
        placement.Flags = 4; // WPF_ASYNCWINDOWPLACEMENT: do not block on another app's UI thread.
        placement.Show = maximized ? 3 : 4; // Normal windows are restored without activating them.
        return SetWindowPlacement(window.Handle, ref placement);
    }

    // WINDOWPLACEMENT normal rectangles use workspace coordinates, unlike GetWindowRect/SetWindowPos.
    internal static Rectangle ToScreen(Rectangle rect, WorkspaceDisplay display, bool toolWindow = false) =>
        toolWindow ? rect : new(rect.X + display.WorkArea.X - display.Bounds.X,
            rect.Y + display.WorkArea.Y - display.Bounds.Y, rect.Width, rect.Height);
    internal static Rectangle ToWorkspace(Rectangle rect, WorkspaceDisplay display, bool toolWindow = false) =>
        toolWindow ? rect : new(rect.X - display.WorkArea.X + display.Bounds.X,
            rect.Y - display.WorkArea.Y + display.Bounds.Y, rect.Width, rect.Height);

    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
        public NativeRect(Rectangle rect) { Left = rect.Left; Top = rect.Top; Right = rect.Right; Bottom = rect.Bottom; }
        public readonly Rectangle Rectangle => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Placement
    {
        public int Length, Flags, Show;
        public Point Min, Max;
        public NativeRect Normal;
        public static Placement Create() => new() { Length = Marshal.SizeOf<Placement>() };
    }
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr window, ref Placement placement);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPlacement(IntPtr window, ref Placement placement);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int maximum);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int maximum);
}

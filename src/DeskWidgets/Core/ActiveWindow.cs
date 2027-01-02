using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DeskWidgets.Core;

public sealed record ForegroundInfo(IntPtr Handle, string App, string Title, string? Path = null);

/// <summary>Öndeki pencerenin uygulama adı ve başlığı. DeskWidgets'ın kendi pencereleri ve masaüstü sayılmaz.</summary>
public sealed class ActiveWindow
{
    private readonly Dictionary<int, string> _names = new();
    private readonly Dictionary<int, string?> _paths = new();

    /// <summary>Son görülen başka uygulama penceresi; kapandıysa null.</summary>
    public ForegroundInfo? Last { get; private set; }

    public ForegroundInfo? Read()
    {
        var window = GetForegroundWindow();
        GetWindowThreadProcessId(window, out var processId);
        var className = new StringBuilder(64);
        GetClassName(window, className, className.Capacity);

        if (className.ToString() is "Progman" or "WorkerW") Last = null;
        else if (window != IntPtr.Zero && processId != Environment.ProcessId && className.ToString() != "Shell_TrayWnd")
        {
            var title = new StringBuilder(200);
            GetWindowText(window, title, title.Capacity);
            // Mağaza uygulamalarının çerçevesi ortak bir sürece ait; adı başlıktan al.
            Last = className.ToString() == "ApplicationFrameWindow"
                ? new ForegroundInfo(window, title.ToString(), "")
                : new ForegroundInfo(window, AppName(processId), title.ToString(), _paths.GetValueOrDefault(processId));
        }
        else if (Last is not null && !IsWindow(Last.Handle)) Last = null;
        return Last;
    }

    private string AppName(int processId)
    {
        if (_names.TryGetValue(processId, out var cached)) return cached;
        string name = "";
        try
        {
            using var process = Process.GetProcessById(processId);
            name = process.ProcessName;
            if (_paths.Count > 200) _paths.Clear();
            _paths[processId] = process.MainModule?.FileName;
            var description = process.MainModule?.FileVersionInfo.FileDescription;
            if (!string.IsNullOrWhiteSpace(description) && !description.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = description;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or FileNotFoundException)
        {
            // Yönetici süreçlerinin dosya bilgisi okunamaz; süreç adı yeter.
        }
        if (_names.Count > 200) _names.Clear();
        return _names[processId] = AppNames.Clean(name);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
}

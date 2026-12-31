using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DeskWidgets.Docking;

/// <summary>Görev çubuğunda görünen pencereler, uygulamaya göre gruplanmış.</summary>
public sealed record RunningApp(string Key, string ExePath, string Name, IReadOnlyList<IntPtr> Windows);

public static class RunningApps
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);

    public static List<RunningApp> Read()
    {
        var found = new List<(string Key, string Exe, IntPtr Window)>();
        EnumWindows((window, _) =>
        {
            if (!IsTaskbarWindow(window)) return true;
            GetWindowThreadProcessId(window, out var processId);
            if (processId == Environment.ProcessId) return true;

            var exe = ExePath(processId);
            var key = Key(WindowAppId(window) ?? PackagedAppId(processId), exe);
            if (key.Length > 0) found.Add((key, exe, window));
            return true;
        }, IntPtr.Zero);

        return found.GroupBy(f => f.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new RunningApp(g.Key, g.First().Exe, Name(g.First().Exe, g.First().Window), g.Select(f => f.Window).ToList()))
            .ToList();
    }

    /// <summary>
    /// Pencerenin gruplanacağı kimlik. Windows 10'da klasör pencereleri kimlik bildirmez; sabitlenen
    /// "Dosya Gezgini" ile eşleşmezse Dock'ta ikinci bir Gezgin simgesi çıkar.
    /// </summary>
    internal static string Key(string? appId, string exe) =>
        appId ?? (exe.Equals(Explorer, StringComparison.OrdinalIgnoreCase) ? "Microsoft.Windows.Explorer" : exe);

    private static readonly string Explorer =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    private static bool IsTaskbarWindow(IntPtr window)
    {
        const int exStyle = -20, toolWindow = 0x80, appWindow = 0x40000, noActivate = 0x08000000, cloaked = 14;
        if (!IsWindowVisible(window) || GetWindowTextLength(window) == 0) return false;

        int style = GetWindowLong(window, exStyle);
        if ((style & appWindow) == 0 && ((style & (toolWindow | noActivate)) != 0 || GetWindow(window, 4) != IntPtr.Zero)) return false;

        // Arka planda askıda bekleyen mağaza uygulamaları ve diğer sanal masaüstleri.
        return DwmGetWindowAttribute(window, cloaked, out int hidden, sizeof(int)) != 0 || hidden == 0;
    }

    private static string Name(string exe, IntPtr window)
    {
        // Mağaza uygulamalarının çerçevesi ortak bir sürece ait; adı başlıktan al.
        if (exe.Length == 0 || exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            var title = new StringBuilder(100);
            GetWindowText(window, title, title.Capacity);
            return Core.AppNames.Clean(title.ToString());
        }
        if (Names.TryGetValue(exe, out var name)) return name;
        name = Path.GetFileNameWithoutExtension(exe);
        try
        {
            var description = FileVersionInfo.GetVersionInfo(exe).FileDescription;
            if (!string.IsNullOrWhiteSpace(description) && !description.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = description;
        }
        catch (FileNotFoundException)
        {
            // Süreç bu arada güncellenmiş ya da silinmiş olabilir.
        }
        return Names[exe] = Core.AppNames.Clean(name);
    }

    [ThreadStatic] private static char[]? _pathBuffer;
    [ThreadStatic] private static char[]? _appIdBuffer;

    internal static string ExePath(int processId)
    {
        var process = OpenProcess(0x1000, false, processId);
        if (process == IntPtr.Zero) return "";
        try
        {
            var path = _pathBuffer ??= new char[1024];
            int length = path.Length;
            return QueryFullProcessImageName(process, 0, path, ref length) ? new string(path, 0, length) : "";
        }
        finally
        {
            CloseHandle(process);
        }
    }

    internal static string? PackagedAppId(int processId)
    {
        var process = OpenProcess(0x1000, false, processId);
        if (process == IntPtr.Zero) return null;
        try
        {
            int length = 260;
            var id = _appIdBuffer ??= new char[length];
            return GetApplicationUserModelId(process, ref length, id) == 0 && length > 0 && length <= id.Length ? new string(id, 0, length - 1) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    /// <summary>Pencerenin görev çubuğunda gruplandığı kimlik (varsa).</summary>
    private static string? WindowAppId(IntPtr window)
    {
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(window, ref iid, out var store) != 0) return null;
        try
        {
            var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
            if (store.GetValue(ref key, out var value) != 0) return null;
            var text = value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : null;
            PropVariantClear(ref value);
            return string.IsNullOrEmpty(text) ? null : text;
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid Format;
        public int Id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type, Reserved1, Reserved2, Reserved3;
        public IntPtr Pointer, Extra;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    private delegate bool EnumProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(IntPtr window, ref Guid iid, out IPropertyStore store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int processId);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr process, int flags, [Out] char[] path, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(IntPtr process, ref int length, [Out] char[] id);
}

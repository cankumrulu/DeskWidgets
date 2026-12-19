using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace DeskWidgets.Core;

/// <summary>
/// Windows görev çubuğunu tamamen görünmez yapar ve geri getirir.
/// Önce "otomatik gizle" açılır (ekran alanı boşalsın), sonra pencere saklanır; Explorer geri getirirse yeniden saklanır.
/// </summary>
public sealed class TaskbarHider
{
    private const int AbmGetState = 4, AbmSetState = 10, AutoHide = 1;
    private const int SwHide = 0, SwShowNoActivate = 8;

    private readonly AppSettings _settings;
    private readonly Action _save;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private bool _hiding;
    private Process? _watchdog;

    public const string WatchArgument = "--watch-taskbar";

    public TaskbarHider(AppSettings settings, Action save)
    {
        _settings = settings;
        _save = save;
        _timer.Tick += (_, _) => Show(false);
    }

    public void Apply(bool hide)
    {
        if (hide) Hide();
        // Önceki çalışma düzgün kapanmadıysa da eski durum ayarlarda kayıtlıdır.
        else if (_hiding || _settings.TaskbarStateBeforeHide is not null) Restore(forget: true);
    }

    private void Hide()
    {
        if (_hiding) return;
        _hiding = true;

        var data = NewData();
        if (_settings.TaskbarStateBeforeHide is null)
        {
            _settings.TaskbarStateBeforeHide = (int)SHAppBarMessage(AbmGetState, ref data);
            _save();
        }
        data.LParam = AutoHide;
        SHAppBarMessage(AbmSetState, ref data);
        Show(false);
        _timer.Start();
        StartWatchdog(_settings.TaskbarStateBeforeHide.Value);
    }

    /// <summary>Görev çubuğunu eski haline getirir. Uygulama kapanırken de çağrılır.</summary>
    public void Restore(bool forget = false)
    {
        _timer.Stop();
        _hiding = false;
        StopWatchdog();
        if (_settings.TaskbarStateBeforeHide is not { } state) return;

        BringBack(state);
        if (!forget) return;
        _settings.TaskbarStateBeforeHide = null;
        _save();
    }

    /// <summary>
    /// Bekçi işlemin işi: uygulama sonlandırılırsa (Görev Yöneticisi, çökme) kapanış kodu çalışmaz,
    /// görev çubuğunu bu ikinci işlem geri getirir. Düzgün kapanışta önce bekçi durdurulur.
    /// </summary>
    public static void WatchAndRestore(int processId, int state)
    {
        try
        {
            using var parent = Process.GetProcessById(processId);
            parent.WaitForExit();
        }
        catch (ArgumentException)
        {
            // Uygulama çoktan kapanmış.
        }
        BringBack(state);
    }

    private void StartWatchdog(int state)
    {
        try
        {
            _watchdog = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {
                ArgumentList = { WatchArgument, Environment.ProcessId.ToString(), state.ToString() },
                UseShellExecute = false,
            });
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Logger.Error("Görev çubuğu bekçisi başlatılamadı", ex);
        }
    }

    private void StopWatchdog()
    {
        try
        {
            _watchdog?.Kill();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Zaten kapanmış.
        }
        _watchdog?.Dispose();
        _watchdog = null;
    }

    private static void BringBack(int state)
    {
        Show(true);
        var data = NewData();
        data.LParam = state;
        SHAppBarMessage(AbmSetState, ref data);
    }

    private static void Show(bool visible)
    {
        EnumWindows((window, _) =>
        {
            var name = new StringBuilder(64);
            GetClassName(window, name, name.Capacity);
            // Birincil ve ikinci ekranların görev çubukları.
            if (name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" && IsWindowVisible(window) != visible)
                ShowWindow(window, visible ? SwShowNoActivate : SwHide);
            return true;
        }, IntPtr.Zero);
    }

    private static AppBarData NewData() => new()
    {
        Size = Marshal.SizeOf<AppBarData>(),
        Window = FindWindow("Shell_TrayWnd", null),
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int Size;
        public IntPtr Window;
        public int CallbackMessage, Edge, Left, Top, Right, Bottom;
        public nint LParam;
    }

    private delegate bool EnumProc(IntPtr window, IntPtr parameter);

    [DllImport("shell32.dll")] private static extern nint SHAppBarMessage(int message, ref AppBarData data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
}

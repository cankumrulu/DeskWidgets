using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using DeskWidgets.Tools;

namespace DeskWidgets.Core;

/// <summary>
/// Explorer'da ya da masaüstünde bir dosya seçiliyken Space'e basınca önizleme açar (macOS "Quick Look" gibi).
/// Düşük seviyeli bir klavye kancası kullanır; yalnızca dosya listesi odaktayken, tuşlara başka bir şey eşlik etmiyorken
/// ve kullanıcı o sırada yazı yazmıyorken (Explorer'ın harfle arama özelliği bozulmasın) Space'i yutar.
/// </summary>
public sealed class SpacePreviewService : IDisposable
{
    private const int WhKeyboardLl = 13, WmKeyDown = 0x100, VkSpace = 0x20;
    private static readonly TimeSpan TypingGap = TimeSpan.FromMilliseconds(900);

    private readonly HookProc _proc;
    private readonly Func<bool> _enabled;
    private readonly Action<IntPtr, List<string>> _show;
    private IntPtr _hook;
    private DateTime _lastTyped = DateTime.MinValue;
    private bool _busy;

    public SpacePreviewService(Func<bool> enabled, Action<IntPtr, List<string>> show)
    {
        _enabled = enabled;
        _show = show;
        _proc = Callback; // Temsilci toplanmasın diye alanda tutulur.
        _hook = SetWindowsHookEx(WhKeyboardLl, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) Logger.Error("Space önizleme için klavye kancası kurulamadı");
    }

    private IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        // Burada hızlı olmak şart (Windows yavaş kancayı devre dışı bırakır): yalnızca ucuz kontroller.
        if (code >= 0 && wParam.ToInt32() == WmKeyDown)
        {
            int key = Marshal.ReadInt32(lParam);
            if (key == VkSpace)
            {
                if (ShouldHandle(out var foreground))
                {
                    _busy = true;
                    Application.Current.Dispatcher.BeginInvoke(new Action(() => Open(foreground)));
                    return (IntPtr)1; // Space Explorer'a gitmesin.
                }
            }
            else if (IsTypingKey(key))
            {
                _lastTyped = DateTime.UtcNow;
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private bool ShouldHandle(out IntPtr foreground)
    {
        foreground = IntPtr.Zero;
        if (_busy || !_enabled() || DateTime.UtcNow - _lastTyped < TypingGap) return false;
        if (Pressed(0x11) || Pressed(0x12) || Pressed(0x10) || Pressed(0x5B) || Pressed(0x5C)) return false;

        foreground = GetForegroundWindow();
        if (FileSelection.ClassOf(foreground) is not ("CabinetWClass" or "Progman" or "WorkerW")) return false;

        // Odak yeniden adlandırma ya da arama kutusundaysa Space boşluk yazmak içindir.
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        uint thread = GetWindowThreadProcessId(foreground, out _);
        if (!GetGUIThreadInfo(thread, ref info) || info.Focus == IntPtr.Zero) return false;
        return FileSelection.ClassOf(info.Focus) is "DirectUIHWND" or "SysListView32";
    }

    private async void Open(IntPtr foreground)
    {
        try
        {
            var paths = await Task.Run(() => OnSta(() => FileSelection.Read(foreground)));
            if (paths.Count > 0) _show(foreground, paths);
        }
        catch (Exception ex)
        {
            Logger.Error("Önizleme açılamadı", ex);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Kabuk COM nesneleri için STA iş parçacığında çalıştırır.</summary>
    private static T OnSta<T>(Func<T> work)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw error;
        return result;
    }

    private static bool IsTypingKey(int key) =>
        key is (>= 0x30 and <= 0x5A) or (>= 0x60 and <= 0x6F) or (>= 0xBA and <= 0xC0) or (>= 0xDB and <= 0xDF);

    private static bool Pressed(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    public void Dispose()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size, Flags;
        public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}

using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace DeskWidgets.Core;

/// <summary>Windows tuşuna tek başına basılıp bırakıldığını ayıklar; Win+E gibi birleşimlere karışmaz.</summary>
public sealed class LoneWinKey
{
    private const int LeftWin = 0x5B, RightWin = 0x5C;
    private bool _down, _used;

    public static bool IsWin(int key) => key is LeftWin or RightWin;

    /// <summary>Win tuşu başka hiçbir tuşa basılmadan bırakıldıysa true.</summary>
    public bool Feed(int key, bool down)
    {
        if (IsWin(key))
        {
            if (down)
            {
                // Basılı tutunca gelen tekrarlar "kullanıldı" bilgisini silmesin.
                if (!_down) _used = false;
                _down = true;
                return false;
            }
            bool lone = _down && !_used;
            _down = false;
            return lone;
        }
        if (_down) _used = true;
        return false;
    }
}

/// <summary>
/// İsteğe bağlı: Windows tuşu Windows'un Başlat menüsü yerine <see cref="StartPanel"/>'i açar.
/// Yalnızca ayar açıkken klavye kancası kurulur. Ctrl+Esc her zaman Windows menüsünü açar.
/// </summary>
public sealed class WinKeyService : IDisposable
{
    private const int WhKeyboardLl = 13, WmKeyDown = 0x100, WmSysKeyDown = 0x104, Injected = 0x10;
    /// <summary>Hiçbir işlevi olmayan tuş kodu: araya girince Windows, Win tuşunu "tek başına" saymaz.</summary>
    private const byte Dummy = 0xE8;

    private readonly Func<bool> _enabled;
    private readonly Action _open;
    private readonly HookProc _proc;
    private readonly LoneWinKey _state = new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private IntPtr _hook;

    public WinKeyService(Func<bool> enabled, Action open)
    {
        _enabled = enabled;
        _open = open;
        _proc = Callback; // Temsilci toplanmasın diye alanda tutulur.
        Sync();
    }

    /// <summary>Ayara göre kancayı kurar ya da kaldırır.</summary>
    public void Sync()
    {
        if (_enabled() && _hook == IntPtr.Zero)
        {
            _hook = SetWindowsHookEx(WhKeyboardLl, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) Logger.Error("Windows tuşu için klavye kancası kurulamadı");
        }
        else if (!_enabled()) Dispose();
    }

    private IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        // Burada hızlı olmak şart: Windows yavaş kancayı devre dışı bırakır.
        if (code >= 0 && (Marshal.ReadInt32(lParam, 8) & Injected) == 0)
        {
            int message = wParam.ToInt32();
            if (_state.Feed(Marshal.ReadInt32(lParam), message is WmKeyDown or WmSysKeyDown))
            {
                keybd_event(Dummy, 0, 0, UIntPtr.Zero);
                keybd_event(Dummy, 0, 0x2, UIntPtr.Zero);
                _dispatcher.BeginInvoke(_open);
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}

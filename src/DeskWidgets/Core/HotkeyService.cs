using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DeskWidgets.Core;

/// <summary>Sistem genelinde Ctrl+Alt+tuş kısayolu.</summary>
public sealed class HotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x1, ModControl = 0x2, ModNoRepeat = 0x4000;
    public const uint KeyW = 0x57, KeyK = 0x4B, KeyX = 0x58, KeyO = 0x4F, KeyU = 0x55, KeyV = 0x56, KeyR = 0x52, KeyP = 0x50, KeyB = 0x42;
    private const int Id = 1;

    private readonly HwndSource _source;
    private readonly Action _pressed;

    public HotkeyService(uint key, Action pressed)
    {
        _pressed = pressed;
        // Yalnızca mesaj alan görünmez pencere.
        _source = new HwndSource(new HwndSourceParameters($"DeskWidgets.Hotkey.{key}") { ParentWindow = new IntPtr(-3) });
        _source.AddHook(Hook);
        if (!RegisterHotKey(_source.Handle, Id, ModControl | ModAlt | ModNoRepeat, key))
            Logger.Error($"Ctrl+Alt+{(char)key} kısayolu alınamadı; başka bir uygulama kullanıyor olabilir");
    }

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey && wParam.ToInt32() == Id)
        {
            _pressed();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterHotKey(_source.Handle, Id);
        _source.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

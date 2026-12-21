using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DeskWidgets.Core;

/// <summary>Sistem genelinde tek bir kısayol kaydı.</summary>
public sealed class HotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const int Id = 1;

    private readonly HwndSource _source;
    private readonly Action _pressed;

    /// <summary>Windows kaydı kabul etti mi (başka uygulama kullanıyorsa etmez).</summary>
    public bool Registered { get; }

    public HotkeyService(uint modifiers, uint key, Action pressed)
    {
        _pressed = pressed;
        // Yalnızca mesaj alan görünmez pencere.
        _source = new HwndSource(new HwndSourceParameters($"DeskWidgets.Hotkey.{modifiers}.{key}") { ParentWindow = new IntPtr(-3) });
        _source.AddHook(Hook);
        Registered = RegisterHotKey(_source.Handle, Id, modifiers | ModNoRepeat, key);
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
        if (Registered) UnregisterHotKey(_source.Handle, Id);
        _source.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

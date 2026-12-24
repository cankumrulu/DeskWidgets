using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

/// <summary>
/// Pencereyi ana ekranın üstüne yapıştırır ve Windows'tan o alanı ayırır (görev çubuğu gibi):
/// büyütülen pencereler çubuğun altından başlar.
/// </summary>
public sealed class AppBar : IDisposable
{
    private const int AbmNew = 0, AbmRemove = 1, AbmQueryPos = 2, AbmSetPos = 3;
    private const int AbeTop = 1, AbnPosChanged = 1;
    private const int WmDisplayChange = 0x007E;
    private const int GwlExStyle = -20, WsExToolWindow = 0x80;

    private readonly Window _window;
    private readonly double _height;
    private readonly HwndSource _source;
    private readonly Func<Forms.Screen> _monitor;
    private readonly int _message = RegisterWindowMessage("DeskWidgets.AppBar");
    private bool _registered;
    private bool _disposed;

    /// <summary>Çubuğun alt kenarı (WPF birimi); konum her değiştiğinde güncellenir.</summary>
    public double Bottom { get; private set; }
    public Rect Bounds { get; private set; }
    public event Action? Positioned;

    /// <param name="window">Kaynağı oluşmuş (SourceInitialized) pencere.</param>
    public AppBar(Window window, double height, Func<Forms.Screen>? monitor = null)
    {
        _window = window;
        _height = height;
        _monitor = monitor ?? (() => Forms.Screen.PrimaryScreen!);
        var handle = new WindowInteropHelper(window).Handle;
        _source = HwndSource.FromHwnd(handle)!;

        // Alt+Tab listesinde görünmesin.
        SetWindowLong(handle, GwlExStyle, GetWindowLong(handle, GwlExStyle) | WsExToolWindow);

        _source.AddHook(Hook);
        _window.DpiChanged += DpiChanged;
        var data = Data();
        _registered = SHAppBarMessage(AbmNew, ref data) != IntPtr.Zero;
        Position();
    }

    private AppBarData Data() => new()
    {
        Size = Marshal.SizeOf<AppBarData>(),
        Window = _source.Handle,
        CallbackMessage = _message,
        Edge = AbeTop,
    };

    public void Position()
    {
        if (_disposed) return;
        var screen = _monitor().Bounds;
        Matrix transform = _source.CompositionTarget.TransformToDevice;
        int height = (int)Math.Round(_height * transform.M22);

        var data = Data();
        data.Rect = new NativeRect { Left = screen.Left, Top = screen.Top, Right = screen.Right, Bottom = screen.Top + height };
        if (_registered)
        {
            SHAppBarMessage(AbmQueryPos, ref data);
            data.Rect.Bottom = data.Rect.Top + height;
            SHAppBarMessage(AbmSetPos, ref data);
        }

        var rect = data.Rect;
        const uint noZOrderNoActivate = 0x0004 | 0x0010;
        SetWindowPos(_source.Handle, IntPtr.Zero, rect.Left, rect.Top, rect.Right - rect.Left, height, noZOrderNoActivate);
        Bottom = rect.Bottom / transform.M22;
        Bounds = new Rect(rect.Left, rect.Top, rect.Right - rect.Left, height);
        Positioned?.Invoke();
    }

    private void DpiChanged(object sender, DpiChangedEventArgs args) => _window.Dispatcher.BeginInvoke(Position);

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmDisplayChange || (message == _message && wParam.ToInt32() == AbnPosChanged))
            _window.Dispatcher.BeginInvoke(Position);
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _source.RemoveHook(Hook);
        _window.DpiChanged -= DpiChanged;
        if (!_registered) return;
        var data = Data();
        SHAppBarMessage(AbmRemove, ref data);
        _registered = false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int Size;
        public IntPtr Window;
        public int CallbackMessage;
        public int Edge;
        public NativeRect Rect;
        public IntPtr Param;
    }

    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(int message, ref AppBarData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
}

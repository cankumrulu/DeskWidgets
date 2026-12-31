using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace DeskWidgets.Tools;

// IMFMediaEngineEx windowed playback. No CPU frame copies or WPF video surfaces.
public sealed partial class GpuWallpaper : IDisposable
{
    [DllImport("mfplat")] private static extern int MFStartup(int version, int flags);
    [DllImport("mfplat")] private static extern int MFShutdown();
    [DllImport("mfplat")] private static extern int MFCreateAttributes(out IntPtr attributes, int count);
    [DllImport("mfplat")] private static extern int MFCreateDXGIDeviceManager(out uint token, out IntPtr manager);
    [DllImport("d3d11")] private static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr software,
        int flags, IntPtr levels, int count, int sdk, out IntPtr device, out int level, out IntPtr context);
    [DllImport("ole32")] private static extern int CoCreateInstance(in Guid clsid, IntPtr outer, int context, in Guid iid, out IntPtr obj);
    [DllImport("kernel32")] private static extern bool SetEvent(IntPtr handle);

    [ComVisible(true), Guid("fee7c112-e776-42b5-9bbf-0048524e2bd5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface INotify { [PreserveSig] int EventNotify(int id, IntPtr param, int detail); }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class Notify(GpuWallpaper owner) : INotify
    {
        public int EventNotify(int id, IntPtr param, int detail)
        {
            if (id == 1008) SetEvent(param);
            if (id is 5 or 10 or 14 or 1009)
                owner._dispatcher.BeginInvoke(() => owner.Event(id));
            return 0;
        }
    }

    // SDK vtable indices include IUnknown. Keep the native pointers on the host dispatcher.
    private delegate int Attr(IntPtr self, in Guid key, IntPtr value);
    private delegate int UInt32Attr(IntPtr self, in Guid key, uint value);
    private delegate int UInt64Attr(IntPtr self, in Guid key, ulong value);
    private delegate int ResetDevice(IntPtr self, IntPtr device, uint token);
    private delegate int Create(IntPtr self, int flags, IntPtr attributes, out IntPtr engine);
    private delegate int Call(IntPtr self);
    private delegate int Flag(IntPtr self, int value);
    private delegate int Source(IntPtr self, [MarshalAs(UnmanagedType.BStr)] string uri);
    private delegate int Size(IntPtr self, out int width, out int height);
    private delegate int StreamRect(IntPtr self, in Crop crop, in Rect destination, in uint border);
    private delegate int Statistics(IntPtr self, int statistic, out Variant result);
    private delegate double Time(IntPtr self);
    private delegate int Seek(IntPtr self, double seconds);
    [StructLayout(LayoutKind.Sequential)] private struct Crop { public float Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Explicit, Size=24)] private struct Variant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public uint Count;
    }
    private static T Method<T>(IntPtr obj, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size));
    private static void Check(int hr) => Marshal.ThrowExceptionForHR(hr);
    private static void Free(IntPtr p) { if (p != 0) Marshal.Release(p); }

    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Action _failure, _firstFrame;
    private readonly int _width, _height;
    private IntPtr _engine;
    private bool _paused, _muted = true, _fit, _ready;
    internal int Width { get; private set; }
    internal int Height { get; private set; }

    private Direct? _direct;
    private readonly IntPtr _window;
    private readonly string _file;
    internal bool IsDirect => _direct != null;
    internal GpuWallpaper(IntPtr window, int width, int height, string file, Action failure, double resume, Action firstFrame, bool muted)
    {
        (_width, _height, _failure) = (width, height, failure);
        _firstFrame = firstFrame;
        (_window, _file) = (window, file);
        if (muted && file.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
            _direct = new Direct(this,window,file,resume);
        else StartEngine(window,file,resume);
    }

    private void RetryEngine()
    {
        if (_disposed || _direct == null) return;
        var position = _direct.Position;
        _direct.Dispose();
        _direct = null;
        try { StartEngine(_window,_file,position); }
        catch { _failure(); }
    }

    private bool _started;
    private void StartEngine(IntPtr window, string file, double resume)
    {
        _resume = resume;
        Check(MFStartup(0x20070, 0));
        _started = true;
        IntPtr attrs=0, callback=0, factory=0, engine=0, manager=0, device=0, context=0, guard=0;
        try
        {
            Check(D3D11CreateDevice(0, 1, 0, 0x820, 0, 0, 7, out device, out _, out context));
            var multi = new Guid("9b7e4e00-342c-4106-a19f-4f2704f689f0");
            Check(Marshal.QueryInterface(device, ref multi, out guard));
            Method<Flag>(guard, 5)(guard, 1); // ID3D10Multithread.SetMultithreadProtected
            Check(MFCreateDXGIDeviceManager(out var token, out manager));
            Check(Method<ResetDevice>(manager, 7)(manager, device, token));
            Check(MFCreateAttributes(out attrs, 4));
            // MF_LOW_LATENCY: avoid queuing extra decoded surfaces.
            Check(Method<UInt32Attr>(attrs, 21)(attrs, new Guid("9c27891a-ed7a-40e1-88e8-b22727a024ee"), 1));
            callback = Marshal.GetComInterfaceForObject(new Notify(this), typeof(INotify));
            var set = Method<Attr>(attrs, 27);
            Check(set(attrs, new Guid("c60381b8-83a4-41f8-a3d0-de05076849a9"), callback));
            Check(set(attrs, new Guid("065702da-1094-486d-8617-ee7cc4ee4648"), manager));
            Check(Method<UInt64Attr>(attrs, 22)(attrs, new Guid("d988879b-67c9-4d92-baa7-6eadd446039d"), (ulong)window));
            Check(CoCreateInstance(new Guid("b44392da-499b-446b-a4cb-005fead0e6d5"), 0, 1,
                new Guid("4d645ace-26aa-4688-9be1-df3516990b93"), out factory));
            const int realTimeMode = 8;
            Check(Method<Create>(factory, 3)(factory, realTimeMode, attrs, out engine));
            var iid = new Guid("83015ead-b1e6-40d0-a98a-37145ffe1ad1");
            Check(Marshal.QueryInterface(engine, ref iid, out _engine));
            Check(Method<Flag>(_engine, 35)(_engine, 1)); // SetMuted
            Check(Method<Flag>(_engine, 31)(_engine, 1)); // SetLoop
            Check(Method<Source>(_engine, 6)(_engine, new Uri(file).AbsoluteUri));
            Check(Method<Call>(_engine, 32)(_engine));
        }
        catch { Dispose(); throw; }
        finally
        {
            Free(engine); Free(factory); Free(attrs); Free(callback);
            Free(manager); Free(guard); Free(context); Free(device);
        }
    }

    private double _resume;
    private void Event(int id)
    {
        if (_engine == 0) return;
        if (id == 1009) { _firstFrame(); return; }
        if (id == 5) { _failure(); return; }
        try
        {
            Check(Method<Size>(_engine, 40)(_engine, out var w, out var h));
            if (w <= 0 || h <= 0) return;
            Width = w;
            Height = h;
            _ready = true;
            Resize();
            if (_resume > 0 && id == 14)
            {
                Position = _resume;
                _resume = 0;
            }
        }
        catch { _failure(); }
    }

    private void Resize()
    {
        var ratio = (double)Width * _height / (Height * (double)_width);
        var crop = new Crop { Right = 1, Bottom = 1 };
        var dst = new Rect { Right = _width, Bottom = _height };
        if (_fit)
        {
            dst.Left = (int)Math.Round(_width * (1 - Math.Min(1, ratio)) / 2);
            dst.Top = (int)Math.Round(_height * (1 - Math.Min(1, 1 / ratio)) / 2);
            dst.Right -= dst.Left;
            dst.Bottom -= dst.Top;
        }
        else
        {
            crop.Left = (float)((1 - Math.Min(1, 1 / ratio)) / 2);
            crop.Top = (float)((1 - Math.Min(1, ratio)) / 2);
            crop.Right -= crop.Left;
            crop.Bottom -= crop.Top;
        }
        Check(Method<StreamRect>(_engine, 47)(_engine, crop, dst, 0xff000000));
    }

    internal void Update(bool pause, bool muted, bool fit)
    {
        if (_direct != null)
        {
            if (muted) { _direct.Update(pause,fit); return; }
            RetryEngine();
            if (_disposed) return;
        }
        if (_fit != fit) { _fit = fit; if (_ready) Resize(); }
        muted |= pause;
        if (_muted != muted)
        {
            Check(Method<Flag>(_engine, 35)(_engine, muted ? 1 : 0));
            _muted = muted;
        }
        if (_paused == pause) return;
        Check(Method<Call>(_engine, pause ? 33 : 32)(_engine));
        _paused = pause;
    }

    internal double Position
    {
        get => _direct?.Position ?? Method<Time>(_engine, 16)(_engine);
        set { if (_direct != null) _direct.Position = value; else Check(Method<Seek>(_engine, 17)(_engine, value)); }
    }
    internal double Duration => _direct?.Duration ?? Method<Time>(_engine, 19)(_engine);
    internal uint Frames(bool dropped)
    {
        if (_direct != null) return dropped ? throw new NotSupportedException() : _direct.Presented;
        Check(Method<Statistics>(_engine, 46)(_engine, dropped ? 1 : 0, out var result));
        return result.Count;
    }

    private bool _disposed;
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _direct?.Dispose();
        if (_engine != 0)
        {
            Method<Call>(_engine, 42)(_engine);
            Free(_engine);
            _engine = 0;
        }
        if (_started) MFShutdown();
    }
}


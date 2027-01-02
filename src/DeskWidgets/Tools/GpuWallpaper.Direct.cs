using System.Diagnostics;
using System.Runtime.InteropServices;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

public sealed partial class GpuWallpaper
{
    // Muted progressive AVC: the reader hands NV12 decoder surfaces directly to
    // the D3D11 video processor. No managed pixel array or queue of decoded frames.
    private sealed class Direct : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SwapDesc
        {
            public int Width, Height, Rate, Denominator, Format, Scan, Scaling, Samples, Quality, Usage, Buffers;
            public IntPtr Window;
            public int Windowed, Effect, Flags;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct StreamData
        {
            public int Enabled, Output, Field, Past, Future;
            public IntPtr Previous, Input, Next, RightPrevious, Right, RightNext;
        }
        [StructLayout(LayoutKind.Explicit, Size=24)]
        private struct Stamp
        {
            [FieldOffset(0)] public ushort Type;
            [FieldOffset(8)] public long Value;
        }
        [DllImport("d3d11")]
        private static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int driver, IntPtr software, int flags,
            IntPtr levels, int count, int sdk, in SwapDesc desc, out IntPtr chain, out IntPtr device, out int level, out IntPtr context);
        [DllImport("mfreadwrite", CharSet=CharSet.Unicode, ExactSpelling=true)]
        private static extern int MFCreateSourceReaderFromURL(string path, IntPtr attributes, out IntPtr reader);
        [DllImport("mfplat")] private static extern int MFCreateMediaType(out IntPtr media);
        private delegate int SetGuid(IntPtr p, in Guid key, in Guid value);
        private delegate int GetGuid(IntPtr p, in Guid key, out Guid value);
        private delegate int GetLong(IntPtr p, in Guid key, out long value);
        private delegate int GetInt(IntPtr p, in Guid key, out int value);
        private delegate int Pair(IntPtr p, int a, int b);
        private delegate int At(IntPtr p, int i, out IntPtr result);
        private delegate int Format(IntPtr p, int i, IntPtr reserved, IntPtr type);
        private delegate int Read(IntPtr p, int stream, int options, out int actual, out int flags, out long stamp, out IntPtr sample);
        private delegate int GetDuration(IntPtr p, int stream, in Guid key, out Stamp time);
        private delegate int Move(IntPtr p, in Guid format, in Stamp position);
        private delegate int Resource(IntPtr p, in Guid key, out IntPtr texture);
        private delegate int Index(IntPtr p, out int index);
        private delegate int BackBuffer(IntPtr p, int index, in Guid key, out IntPtr texture);
        private delegate int Enumerate(IntPtr p, int[] desc, out IntPtr result);
        private delegate int Processor(IntPtr p, IntPtr enumerator, int index, out IntPtr result);
        private delegate int View(IntPtr p, IntPtr resource, IntPtr enumerator, int[] desc, out IntPtr result);
        private delegate void Color(IntPtr p, IntPtr processor, int index, in int value);
        private delegate void Option(IntPtr p, IntPtr processor, int index, int value);
        private delegate void Area(IntPtr p, IntPtr processor, int index, int enabled, in Rect rect);
        private delegate int Blit(IntPtr p, IntPtr processor, IntPtr output, int index, int count, in StreamData data);

        private const int Video = -4;
        private static readonly Guid Texture = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        private static readonly Guid Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        private readonly GpuWallpaper _owner;
        private static readonly Guid Interlaced = new("b1d5830a-deb8-40e3-90fa-389943716461");
        private static readonly Guid DxgiBuffer = new("e7174cfa-1c9e-48b1-8866-626226bfc258");
        private readonly int[] _inputDesc = [0,1,0,0];
        private readonly AutoResetEvent _wake = new(false);
        private readonly Stack<IntPtr> _objects = new();
        private volatile bool _closed, _paused, _fit;
        private long _seek, _position;
        private IntPtr _chain, _reader, _vp, _vc, _vd, _enumerator, _output;
        private bool? _layout;
        internal double Duration;
        internal volatile uint Presented;
        internal double Position
        {
            get => Interlocked.Read(ref _position) / 1e7;
            set { Interlocked.Exchange(ref _seek, (long)(value * 1e7)); Signal(); }
        }

        internal Direct(GpuWallpaper owner, IntPtr hwnd, string file, double resume)
        {
            _owner = owner;
            _seek = resume > 0 ? (long)(resume * 1e7) : -1;
            new Thread(() => Run(hwnd, file)) { IsBackground = true, Name = "Wallpaper DXVA" }.Start();
        }

        private IntPtr Keep(IntPtr p) { _objects.Push(p); return p; }
        private static IntPtr Query(IntPtr p, Guid id)
        {
            Check(Marshal.QueryInterface(p, ref id, out var result));
            return result;
        }
        private void Run(IntPtr hwnd, string file)
        {
            try
            {
                Check(MFStartup(0x20070, 0));
                try
                {
                    Open(hwnd, file);
                    Play();
                }
                finally
                {
                    while (_objects.TryPop(out var p)) Free(p);
                    MFShutdown();
                }
            }
            catch (Exception ex)
            {
                if (_closed) return;
                Logger.Error("DXVA video", ex);
                _owner._dispatcher.BeginInvoke(() => { if (!_closed) _owner.RetryEngine(); });
            }
            finally
            {
                lock (_wake) { _finished = true; _wake.Dispose(); }
            }
        }

        private bool _finished;
        private void Signal()
        {
            lock (_wake) { if (!_finished) _wake.Set(); }
        }

        private void Open(IntPtr hwnd, string file)
        {
            var w = _owner._width;
            var h = _owner._height;
            var desc = new SwapDesc { Width=w, Height=h, Denominator=1, Format=87, Samples=1,
                Usage=32, Buffers=1, Window=hwnd, Windowed=1 };
            Check(D3D11CreateDeviceAndSwapChain(0,1,0,0x820,0,0,7,desc,out _chain,out var device,out _,out var context));
            Keep(device); Keep(context); Keep(_chain);
            var guard = Keep(Query(device,new Guid("9b7e4e00-342c-4106-a19f-4f2704f689f0")));
            Method<Flag>(guard,5)(guard,1);
            Check(MFCreateDXGIDeviceManager(out var token,out var manager));
            Keep(manager);
            Check(Method<ResetDevice>(manager,7)(manager,device,token));
            Check(MFCreateAttributes(out var attrs,2));
            Keep(attrs);
            Check(Method<Attr>(attrs,27)(attrs,new Guid("ec822da2-e1e9-4b29-a0d8-563c719f5269"),manager));
            Check(Method<UInt32Attr>(attrs,21)(attrs,new Guid("9c27891a-ed7a-40e1-88e8-b22727a024ee"),1));
            Check(MFCreateSourceReaderFromURL(file,attrs,out _reader));
            Keep(_reader);
            var select = Method<Pair>(_reader,4);
            Check(select(_reader,-2,0));
            Check(select(_reader,Video,1));
            Check(Method<At>(_reader,6)(_reader,Video,out var native));
            Keep(native);
            Check(Method<GetGuid>(native,10)(native,Subtype,out var codec));
            if (codec != new Guid("34363248-0000-0010-8000-00aa00389b71")) throw new NotSupportedException("Not H264");
            Check(MFCreateMediaType(out var type));
            Keep(type);
            var set = Method<SetGuid>(type,24);
            Check(set(type,new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"),new Guid("73646976-0000-0010-8000-00aa00389b71")));
            Check(set(type,Subtype,new Guid("3231564e-0000-0010-8000-00aa00389b71")));
            Check(Method<Format>(_reader,7)(_reader,Video,0,type));
            Check(Method<At>(_reader,6)(_reader,Video,out var media));
            Keep(media);
            long Long(string key)
            {
                Check(Method<GetLong>(media,8)(media,new Guid(key),out var value));
                return value;
            }
            int Number(string key) => Method<GetInt>(media,7)(media,new Guid(key),out var value) >= 0 ? value : 0;
            var size = Long("1652c33d-d6b2-4012-b834-72030849a37d");
            var rate = Long("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
            var width = _owner.Width = (int)(size >> 32);
            var height = _owner.Height = (int)size;
            if (Method<GetLong>(media,8)(media,new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"),out var aspect) >= 0 &&
                (int)(aspect >> 32) != (int)aspect) throw new NotSupportedException("Non-square pixels");
            var matrix = Number("3e23d450-2c75-4d25-a00e-b91670d12327");
            var range = Number("c21b8ee5-b956-4071-8daf-325edf5cab11");
            if (Number("c380465d-2271-428c-9b83-ecea3b4a85c1") != 0 ||
                Number("e2724bb8-e676-4806-b4b2-a8d6efb44ccd") is not (0 or 2 or 7) || matrix > 2 || range > 2)
                throw new NotSupportedException($"Video format {matrix} {range}");
            Check(Method<GetDuration>(_reader,12)(_reader,-1,new Guid("6c990d33-bb8e-477a-8598-0d5d96fcd88a"),out var duration));
            Duration = duration.Value / 1e7;
            _vd = Keep(Query(device,new Guid("10ec4d5b-975a-4689-b9e4-d0aac30fe333")));
            _vc = Keep(Query(context,new Guid("61f21c45-3c0e-4a74-9cea-67100d9ad5e4")));
            int num = (int)(rate >> 32), den = (int)rate;
            Check(Method<Enumerate>(_vd,10)(_vd,[0,num,den,width,height,num,den,w,h,0],out _enumerator));
            Keep(_enumerator);
            Check(Method<Processor>(_vd,4)(_vd,_enumerator,0,out _vp));
            Keep(_vp);
            Check(Method<BackBuffer>(_chain,9)(_chain,0,Texture,out var back));
            Keep(back);
            Check(Method<View>(_vd,9)(_vd,back,_enumerator,[1,0,0,0],out _output));
            Keep(_output);
            Method<Option>(_vc,37)(_vc,_vp,0,0);
            int color = (matrix == 1 || matrix == 0 && height >= 720 ? 4 : 0) | (range == 1 ? 32 : 16);
            Method<Color>(_vc,28)(_vc,_vp,0,color);
        }

        private void Play()
        {
            var read = Method<Read>(_reader,9);
            var clock = new Stopwatch();
            long origin = 0, skipUntil = 0;
            bool first = true;
            long paceUntil = 0;
            while (!_closed)
            {
                long seek = Interlocked.Exchange(ref _seek,-1);
                if (seek >= 0)
                {
                    Check(Method<Move>(_reader,8)(_reader,Guid.Empty,new Stamp { Type=20, Value=seek }));
                    skipUntil = seek;
                    // Rapidly decoding discarded pre-roll frames can queue hundreds
                    // of MiB on 4K clips. Pace only the seek, never displayed frames.
                    // Bound the delay even on systems with coarse timer resolution.
                    paceUntil = Environment.TickCount64 + 450;
                    clock.Reset();
                }
                Check(read(_reader,Video,0,out _,out var flags,out long time,out var sample));
                try
                {
                    if ((flags & 1) != 0 || (!first && (flags & 0x30) != 0 && skipUntil == 0 && clock.IsRunning))
                        throw new NotSupportedException($"Dynamic format {flags}");
                    if ((flags & 2) != 0)
                    {
                        if (first) throw new InvalidDataException("No frames");
                        Interlocked.CompareExchange(ref _seek,0,-1);
                        continue;
                    }
                    if (sample == 0) continue;
                    if (time < skipUntil)
                    {
                        if (Environment.TickCount64 < paceUntil) _wake.WaitOne(1);
                        continue;
                    }
                    skipUntil = 0;
                    if (!clock.IsRunning) { origin = time; clock.Restart(); }
                    while (!_closed && Interlocked.Read(ref _seek) < 0)
                    {
                        if (_paused && !first)
                        {
                            clock.Stop();
                            _wake.WaitOne();
                            clock.Start();
                            continue;
                        }
                        var remaining = (time - origin - clock.Elapsed.Ticks) / 10000;
                        if (remaining <= 0) break;
                        _wake.WaitOne((int)Math.Min(remaining,1000));
                    }
                    if (_closed || Interlocked.Read(ref _seek) >= 0) continue;
                    if (Method<GetInt>(sample,7)(sample,Interlaced,out var interlaced) >= 0 && interlaced != 0)
                        throw new NotSupportedException("Interlaced");
                    Draw(sample);
                    Interlocked.Exchange(ref _position,time);
                    if (first)
                    {
                        first = false;
                        _owner._dispatcher.BeginInvoke(() => { if (!_closed) _owner._firstFrame(); });
                    }
                }
                finally { Free(sample); }
            }
        }

        private void Draw(IntPtr sample)
        {
            if (_layout != _fit)
            {
                var fit = _fit;
                var ratio = (double)_owner.Width * _owner._height / (_owner.Height * (double)_owner._width);
                var src = new Rect { Right=_owner.Width, Bottom=_owner.Height };
                var dst = new Rect { Right=_owner._width, Bottom=_owner._height };
                ref var area = ref (fit ? ref dst : ref src);
                if (!fit) ratio = 1 / ratio;
                area.Left = (int)Math.Round(area.Right * (1 - Math.Min(1,ratio)) / 2);
                area.Top = (int)Math.Round(area.Bottom * (1 - Math.Min(1,1 / ratio)) / 2);
                area.Right -= area.Left;
                area.Bottom -= area.Top;
                Method<Area>(_vc,30)(_vc,_vp,0,1,src);
                Method<Area>(_vc,31)(_vc,_vp,0,1,dst);
                _layout = fit;
            }
            IntPtr buffer=0, dx=0, texture=0, input=0;
            try
            {
                Check(Method<At>(sample,40)(sample,0,out buffer));
                dx = Query(buffer,DxgiBuffer);
                Check(Method<Resource>(dx,3)(dx,Texture,out texture));
                Check(Method<Index>(dx,4)(dx,out var slice));
                _inputDesc[3] = slice;
                Check(Method<View>(_vd,8)(_vd,texture,_enumerator,_inputDesc,out input));
                Check(Method<Blit>(_vc,53)(_vc,_vp,_output,0,1,new StreamData { Enabled=1, Input=input }));
                Check(Method<Pair>(_chain,8)(_chain,0,0));
                Presented++;
            }
            finally { Free(input); Free(texture); Free(dx); Free(buffer); }
        }

        internal void Update(bool paused, bool fit)
        {
            if (_paused == paused && _fit == fit) return;
            _fit = fit;
            _paused = paused;
            Signal();
        }
        public void Dispose() { _closed = true; Signal(); }
    }
}


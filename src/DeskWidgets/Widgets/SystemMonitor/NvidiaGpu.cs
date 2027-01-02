using System.Runtime.InteropServices;

namespace DeskWidgets.Widgets.SystemMonitor;

public sealed record GpuInfo(uint Temperature, uint Usage, ulong MemoryUsed, ulong MemoryTotal, double? Watts);

/// <summary>
/// NVIDIA ekran kartını sürücüyle gelen NVML kütüphanesinden okur; yönetici izni gerekmez.
/// NVIDIA kart yoksa Read() null döner.
/// </summary>
public static class NvidiaGpu
{
    private static readonly object Gate = new();
    private static Session? _session;
    private static bool _unavailable;

    public static GpuInfo? Read()
    {
        lock (Gate)
        {
            if (_unavailable) return null;
            try
            {
                _session ??= new Session();
                return _session.Read();
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException
                or BadImageFormatException or NotSupportedException)
            {
                _unavailable = true;
                return null;
            }
        }
    }

    internal static void Shutdown()
    {
        lock (Gate)
        {
            _session?.Dispose();
            _session = null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Utilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Memory
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    // Resolve all functions against one owned module. Never retain a delegate past unload.
    private sealed class Session : IDisposable
    {
        private delegate int Lifecycle();
        private delegate int Device(uint index, out IntPtr device);
        private delegate int Temperature(IntPtr device, int sensor, out uint value);
        private delegate int Usage(IntPtr device, out Utilization value);
        private delegate int Vram(IntPtr device, out Memory value);
        private delegate int Power(IntPtr device, out uint value);

        private readonly IntPtr _library;
        private readonly IntPtr _device;
        private readonly Lifecycle _shutdown;
        private readonly Temperature _temperature;
        private readonly Usage _usage;
        private readonly Vram _memory;
        private readonly Power _power;
        private bool _initialized;

        private T Export<T>(string name) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_library, name));

        internal Session()
        {
            _library = NativeLibrary.Load(Path.Combine(Environment.SystemDirectory, "nvml.dll"));
            try
            {
                _shutdown = Export<Lifecycle>("nvmlShutdown");
                _temperature = Export<Temperature>("nvmlDeviceGetTemperature");
                _usage = Export<Usage>("nvmlDeviceGetUtilizationRates");
                _memory = Export<Vram>("nvmlDeviceGetMemoryInfo");
                _power = Export<Power>("nvmlDeviceGetPowerUsage");
                _initialized = Export<Lifecycle>("nvmlInit_v2")() == 0;
                if (!_initialized || Export<Device>("nvmlDeviceGetHandleByIndex_v2")(0, out _device) != 0)
                    throw new NotSupportedException("NVML unavailable");
            }
            catch
            {
                if (_initialized) _shutdown!();
                NativeLibrary.Free(_library);
                throw;
            }
        }

        internal GpuInfo? Read()
        {
            if (_temperature(_device, 0, out var temperature) != 0) return null;
            _usage(_device, out var utilization);
            _memory(_device, out var memory);
            double? watts = _power(_device, out var milliwatts) == 0 ? milliwatts / 1000.0 : null;
            return new GpuInfo(temperature, utilization.Gpu, memory.Used, memory.Total, watts);
        }

        public void Dispose()
        {
            if (!_initialized) return;
            _initialized = false;
            _shutdown();
            NativeLibrary.Free(_library);
        }
    }
}

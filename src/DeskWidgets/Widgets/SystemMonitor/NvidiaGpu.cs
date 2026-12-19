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
    private static IntPtr _device;
    private static bool _unavailable;

    public static GpuInfo? Read()
    {
        lock (Gate)
        {
            if (_unavailable) return null;
            try
            {
                if (_device == IntPtr.Zero && (Init() != 0 || GetHandle(0, out _device) != 0))
                {
                    _unavailable = true;
                    return null;
                }

                if (GetTemperature(_device, 0, out var temperature) != 0) return null;
                GetUtilization(_device, out var utilization);
                GetMemory(_device, out var memory);
                double? watts = GetPower(_device, out var milliwatts) == 0 ? milliwatts / 1000.0 : null;
                return new GpuInfo(temperature, utilization.Gpu, memory.Used, memory.Total, watts);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                _unavailable = true;
                return null;
            }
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

    private const string Nvml = "nvml.dll";

    [DllImport(Nvml, EntryPoint = "nvmlInit_v2"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int Init();

    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetHandleByIndex_v2"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetHandle(uint index, out IntPtr device);

    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetTemperature"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetTemperature(IntPtr device, int sensor, out uint celsius);

    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetUtilizationRates"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetUtilization(IntPtr device, out Utilization utilization);

    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetMemoryInfo"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetMemory(IntPtr device, out Memory memory);

    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetPowerUsage"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetPower(IntPtr device, out uint milliwatts);
}

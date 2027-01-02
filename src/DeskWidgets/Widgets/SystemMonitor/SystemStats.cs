using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace DeskWidgets.Widgets.SystemMonitor;

public sealed record ProcessUsage(string Name, double Cpu, long Memory);

/// <summary>Sistem bilgilerini doğrudan Windows'tan okur (ek paket ve yönetici izni gerektirmez).</summary>
public sealed class SystemStats
{
    private (ulong Idle, ulong Total)[] _cores = Array.Empty<(ulong, ulong)>();
    private ulong _idle;
    private ulong _total;

    private long _received;
    private long _sent;
    private long _networkTime;

    private Dictionary<int, TimeSpan> _processTimes = new();
    private long _processTime;

    /// <summary>Bir önceki çağrıdan bu yana ortalama CPU kullanımı (0–100). İlk çağrıda null.</summary>
    public double? ReadCpu()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;

        // Çekirdek süresi boşta geçen süreyi de içerir.
        ulong total = kernel + user;
        bool first = _total == 0;
        double usage = Usage(idle - _idle, total - _total);
        _idle = idle;
        _total = total;
        return first ? null : usage;
    }

    /// <summary>Her mantıksal işlemcinin kullanımı (0–100). İlk çağrıda boş.</summary>
    public IReadOnlyList<double> ReadCores()
    {
        var info = new ProcessorTimes[Environment.ProcessorCount];
        int size = Marshal.SizeOf<ProcessorTimes>() * info.Length;
        const int SystemProcessorPerformanceInformation = 8;
        if (NtQuerySystemInformation(SystemProcessorPerformanceInformation, info, size, out _) != 0)
            return Array.Empty<double>();

        var now = info.Select(c => ((ulong)c.Idle, (ulong)(c.Kernel + c.User))).ToArray();
        var usage = _cores.Length == now.Length
            ? now.Select((c, i) => Usage(c.Item1 - _cores[i].Idle, c.Item2 - _cores[i].Total)).ToArray()
            : Array.Empty<double>();
        _cores = now;
        return usage;
    }

    private static double Usage(ulong idle, ulong total) =>
        total == 0 ? 0 : Math.Clamp(100.0 * ((double)total - idle) / total, 0, 100);

    /// <summary>Kullanılan ve toplam fiziksel bellek (bayt).</summary>
    public static (ulong Used, ulong Total)? ReadMemory()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref status)) return null;
        return (status.TotalPhys - status.AvailPhys, status.TotalPhys);
    }

    /// <summary>İndirme ve yükleme hızı (bayt/sn). Yalnızca ağ geçidi olan bağdaştırıcılar sayılır.</summary>
    private NetworkInterface[]? _adapters;
    private long _adaptersAt;

    public (double Down, double Up) ReadNetwork()
    {
        // Bağdaştırıcı listesini çıkarmak pahalı: 10 saniyede bir yenilenir, sayaçlar her seferinde okunur.
        if (_adapters is null || Environment.TickCount64 - _adaptersAt > 10_000)
        {
            _adapters = NetworkInterface.GetAllNetworkInterfaces().Where(a => a.OperationalStatus == OperationalStatus.Up &&
                a.NetworkInterfaceType != NetworkInterfaceType.Loopback && a.GetIPProperties().GatewayAddresses.Count > 0).ToArray();
            _adaptersAt = Environment.TickCount64;
        }
        long received = 0, sent = 0;
        foreach (var adapter in _adapters)
        {
            var statistics = adapter.GetIPStatistics();
            received += statistics.BytesReceived;
            sent += statistics.BytesSent;
        }

        long time = Environment.TickCount64;
        double seconds = (time - _networkTime) / 1000.0;
        var rate = _networkTime == 0 || seconds <= 0
            ? (0.0, 0.0)
            // Bağdaştırıcı değişince sayaç geriye gidebilir.
            : (Math.Max(0, received - _received) / seconds, Math.Max(0, sent - _sent) / seconds);
        (_received, _sent, _networkTime) = (received, sent, time);
        return rate;
    }

    /// <summary>En çok CPU kullanan uygulamalar (aynı adlı süreçler toplanır). Arka planda çağır.</summary>
    public IReadOnlyList<ProcessUsage> ReadTopProcesses(int count)
    {
        long time = Environment.TickCount64;
        double elapsed = (time - _processTime) * (double)Environment.ProcessorCount;
        var times = new Dictionary<int, TimeSpan>();
        var apps = new Dictionary<string, ProcessUsage>();

        foreach (var process in Core.ProcessSnapshot.Read().Items)
        {
            if (process.Id == 0) continue; // Boşta işlemi.
            var cpuTime = process.Cpu;
            times[process.Id] = cpuTime;
            double cpu = _processTimes.TryGetValue(process.Id, out var before) && elapsed > 0
                ? Math.Max(0, (cpuTime - before).TotalMilliseconds) / elapsed * 100
                : 0;

            var name = process.Name;
            var sum = apps.GetValueOrDefault(name) ?? new ProcessUsage(name, 0, 0);
            apps[name] = sum with { Cpu = sum.Cpu + cpu, Memory = sum.Memory + process.Memory };
        }

        _processTimes = times;
        _processTime = time;
        return apps.Values.OrderByDescending(p => p.Cpu).ThenByDescending(p => p.Memory).Take(count)
            .Select(p => p with { Name = Core.AppNames.Clean(p.Name) }).ToList();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessorTimes
    {
        public long Idle;
        public long Kernel;
        public long User;
        public long Dpc;
        public long Interrupt;
        public uint InterruptCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, [Out] ProcessorTimes[] info, int length, out int returned);
}

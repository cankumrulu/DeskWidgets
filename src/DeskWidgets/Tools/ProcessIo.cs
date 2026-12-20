using System.Runtime.InteropServices;

namespace DeskWidgets.Tools;

/// <summary>Süreç başına okuma/yazma sayaçları ve açık internet bağlantıları; yönetici izni istemez.
/// (Program başına ağ HIZI yönetici izni gerektirdiği için ölçülmez.)</summary>
public static class ProcessIo
{
    /// <summary>Sürecin açıldığından beri okuduğu + yazdığı bayt; okunamazsa 0.</summary>
    public static long Bytes(int id)
    {
        var handle = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, id);
        if (handle == IntPtr.Zero) return 0;
        try { return GetProcessIoCounters(handle, out var c) ? (long)(c.ReadBytes + c.WriteBytes) : 0; }
        finally { CloseHandle(handle); }
    }

    /// <summary>Süreç numarası → kurulu TCP bağlantısı sayısı (bilgisayarın kendi içindekiler sayılmaz).</summary>
    public static Dictionary<int, int> Connections()
    {
        var counts = new Dictionary<int, int>();
        Count(counts, 2 /* IPv4 */, rowSize: 24, state: 0, remote: 12, pid: 20);
        Count(counts, 23 /* IPv6 */, rowSize: 56, state: 48, remote: 24, pid: 52);
        return counts;
    }

    private static void Count(Dictionary<int, int> counts, int family, int rowSize, int state, int remote, int pid)
    {
        const int OwnerPidConnections = 4, Established = 5;
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, OwnerPidConnections, 0);
        size += 4096; // Arada yeni bağlantı açılabilir.
        var table = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(table, ref size, false, family, OwnerPidConnections, 0) != 0) return;
            var address = new byte[family == 2 ? 4 : 16];
            for (int i = 0, n = Marshal.ReadInt32(table); i < n; i++)
            {
                var row = table + 4 + i * rowSize;
                if (Marshal.ReadInt32(row, state) != Established) continue;
                Marshal.Copy(row + remote, address, 0, address.Length);
                if (System.Net.IPAddress.IsLoopback(new System.Net.IPAddress(address))) continue;
                var owner = Marshal.ReadInt32(row, pid);
                counts[owner] = counts.GetValueOrDefault(owner) + 1;
            }
        }
        finally { Marshal.FreeHGlobal(table); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(int access, bool inherit, int id);

    [DllImport("kernel32.dll")]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("iphlpapi.dll")]
    private static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int family, int tableClass, int reserved);
}

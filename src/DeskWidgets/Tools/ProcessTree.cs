using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeskWidgets.Tools;

/// <summary>Ağaçtaki bir süreç; Depth girinti düzeyi.</summary>
public sealed record ProcessNode(int Id, string Name, int Depth);

/// <summary>Bir programın süreçleri ve onların başlattığı alt süreçler, kimin kimi başlattığına göre.</summary>
public static class ProcessTree
{
    /// <summary>Süreç numarası → (başlatanın numarası, dosya adı).</summary>
    public static Dictionary<int, (int Parent, string Name)> Snapshot()
    {
        var map = new Dictionary<int, (int, string)>();
        var handle = CreateToolhelp32Snapshot(0x2 /* TH32CS_SNAPPROCESS */, 0);
        if (handle == new IntPtr(-1)) return map;
        var entry = new Entry { Size = (uint)Marshal.SizeOf<Entry>() };
        for (var more = Process32FirstW(handle, ref entry); more; more = Process32NextW(handle, ref entry))
            map[(int)entry.Id] = ((int)entry.Parent, entry.Name);
        CloseHandle(handle);
        return map;
    }

    /// <summary>Kökler başlatanı grupta olmayanlar; altlarında başka programdan olsa da çocukları.
    /// <paramref name="startedBy"/> numarası yeniden kullanılmış "sahte baba"ları eler.</summary>
    public static List<ProcessNode> Build(IReadOnlyCollection<int> ids, IReadOnlyDictionary<int, (int Parent, string Name)> map, Func<int, int, bool>? startedBy = null)
    {
        var mine = ids.ToHashSet();
        bool Linked(int parent, int child) => parent != child && parent != 0 && map.ContainsKey(parent) && (startedBy?.Invoke(parent, child) ?? true);
        var children = map.Where(p => Linked(p.Value.Parent, p.Key)).ToLookup(p => p.Value.Parent, p => p.Key);
        var nodes = new List<ProcessNode>();
        var seen = new HashSet<int>();

        void Add(int id, int depth)
        {
            if (!map.TryGetValue(id, out var info) || !seen.Add(id)) return;
            nodes.Add(new ProcessNode(id, info.Name, depth));
            foreach (var child in children[id].OrderBy(c => c)) Add(child, depth + 1);
        }

        foreach (var id in ids.OrderBy(i => i))
            if (!map.TryGetValue(id, out var info) || !(mine.Contains(info.Parent) && Linked(info.Parent, id))) Add(id, 0);
        return nodes;
    }

    /// <summary>Başlatan sayılan süreç çocuktan sonra açıldıysa numarası yeniden kullanılmıştır.</summary>
    public static bool StartedBefore(int parent, int child)
    {
        try
        {
            using var a = Process.GetProcessById(parent);
            using var b = Process.GetProcessById(child);
            return a.StartTime <= b.StartTime;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException or InvalidOperationException) { return false; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Entry
    {
        public uint Size, Usage, Id;
        public IntPtr Heap;
        public uint Module, Threads, Parent;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref Entry entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Process32NextW(IntPtr snapshot, ref Entry entry);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}

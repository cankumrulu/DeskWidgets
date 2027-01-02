using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeskWidgets.Core;

internal readonly record struct ProcessSample(int Id, int Parent, int Session, string Name,
    long Started, TimeSpan Cpu, long Memory);

internal sealed class ProcessSnapshot
{
    internal readonly List<ProcessSample> Items = new(384);
    internal bool Private { get; private set; }

    // SystemProcessInformation, Windows 10/11. Read only the fixed header.
    // The variable-length thread records are skipped via NextEntryOffset.
    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int capacity, out int used);

    internal static ProcessSnapshot Read()
    {
        var result = new ProcessSnapshot();
        if (Environment.Is64BitProcess && result.TryRead())
        {
            result.Private = true;
            return result;
        }
        result.Items.Clear();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    result.Items.Add(new(process.Id, 0, process.SessionId, process.ProcessName, 0,
                        process.TotalProcessorTime, process.WorkingSet64));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
            }
        }
        return result;
    }

    // One reusable buffer across the Dock, process panel and system widgets.
    private static readonly object BufferGate = new();
    private static byte[]? _scratch;

    private bool TryRead()
    {
        lock (BufferGate) return ReadLocked();
    }

    private bool ReadLocked()
    {
        int capacity = _scratch?.Length ?? 1024 * 1024;
        while (capacity <= 32 * 1024 * 1024)
        {
            if (_scratch == null || _scratch.Length < capacity)
                _scratch = GC.AllocateUninitializedArray<byte>(capacity, pinned: true);
            var buffer = _scratch;
            var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                var start = pin.AddrOfPinnedObject();
                int status = NtQuerySystemInformation(5, start, buffer.Length, out int used);
                if (status == unchecked((int)0xC0000004))
                {
                    capacity = Math.Max(buffer.Length * 2, used);
                    continue;
                }
                if (status != 0 || used > buffer.Length || used < 104) return false;
                for (int offset = 0; offset <= used - 104;)
                {
                    var p = start + offset;
                    int next = Marshal.ReadInt32(p);
                    int length = (ushort)Marshal.ReadInt16(p, 56);
                    var name = Marshal.ReadIntPtr(p, 64);
                    long id = Marshal.ReadInt64(p, 80);
                    long memory = Marshal.ReadInt64(p, 8);
                    if (id < 0 || id > int.MaxValue || memory < 0) return false;
                    if (length > 0 && id > 0)
                    {
                        if ((length & 1) != 0 || name < start || name > start + (used - length)) return false;
                        var text = Marshal.PtrToStringUni(name, length / 2)!;
                        if (text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) text = text[..^4];
                        Items.Add(new((int)id, Marshal.ReadInt32(p, 88), Marshal.ReadInt32(p, 100), text,
                            Marshal.ReadInt64(p, 32), TimeSpan.FromTicks(Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48)), memory));
                    }
                    if (next == 0) return Items.Any(item => item.Id == Environment.ProcessId && item.Memory > 0);
                    if (next < 104 || next > used - offset) return false;
                    offset += next;
                }
                return false;
            }
            finally
            {
                pin.Free();
                if (buffer.Length > 4 * 1024 * 1024) _scratch = null;
            }
        }
        return false;
    }

    internal static string? WebViewOwner(int id, IReadOnlyDictionary<int, ProcessSample> map)
    {
        for (int depth = 0; depth < 32 && map.TryGetValue(id, out var child); depth++)
        {
            if (!map.TryGetValue(child.Parent, out var parent) || parent.Started > child.Started) break;
            if (!parent.Name.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase)) return parent.Name;
            id = parent.Id;
        }
        return null;
    }
}

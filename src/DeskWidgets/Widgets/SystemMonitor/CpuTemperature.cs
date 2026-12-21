using System.Runtime.InteropServices;

namespace DeskWidgets.Widgets.SystemMonitor;

/// <summary>
/// İşlemci sıcaklığı, Windows'un ACPI ısı bölgesi sayaçlarından (yönetici izni ya da sürücü istemez).
/// Her bilgisayar bu sayaçları doldurmaz; inandırıcı bir değer yoksa null döner ve hiçbir şey gösterilmez.
/// </summary>
public sealed class CpuTemperature : IDisposable
{
    private const uint FormatDouble = 0x200;
    private const uint MoreData = 0x800007D2;

    private IntPtr _query;
    private readonly IntPtr _counter;

    public CpuTemperature()
    {
        // İngilizce sayaç adı her Windows dilinde çalışır. Değer onda bir Kelvin.
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) return;
        if (PdhAddEnglishCounter(_query, @"\Thermal Zone Information(*)\High Precision Temperature", IntPtr.Zero, out _counter) != 0)
            Dispose();
    }

    /// <summary>°C.</summary>
    public double? Read()
    {
        if (_query == IntPtr.Zero || PdhCollectQueryData(_query) != 0) return null;

        uint size = 0;
        if (PdhGetFormattedCounterArray(_counter, FormatDouble, ref size, out _, IntPtr.Zero) != MoreData) return null;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(_counter, FormatDouble, ref size, out var count, buffer) != 0) return null;
            int stride = Marshal.SizeOf<Item>();
            var zones = new List<double>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<Item>(buffer + i * stride);
                if (item.Status is 0 or 1) zones.Add(item.Value);
            }
            return Pick(zones);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// En sıcak bölge işlemciyi izler. 30 °C altı ve 125 °C üstü değerler boş ya da sabit (uydurma) bölgelerdir.
    /// </summary>
    internal static double? Pick(IEnumerable<double> deciKelvin)
    {
        var plausible = deciKelvin.Select(v => v / 10 - 273.15).Where(c => c is >= 30 and <= 125).ToList();
        return plausible.Count > 0 ? plausible.Max() : null;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public IntPtr Name;
        public uint Status;
        public double Value;
    }

    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? source, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}

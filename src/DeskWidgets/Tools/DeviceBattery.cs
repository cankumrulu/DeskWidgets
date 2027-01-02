using DeskWidgets.Core;
using Windows.Devices.Enumeration;

namespace DeskWidgets.Tools;

/// <summary>Windows, HID, BLE ve XInput okumalarını birleştirir.</summary>
public static class DeviceBattery
{
    public sealed record Device(string Name, int Percent)
    {
        internal string? Receiver { get; init; }
        internal DateTime? LastSeen { get; init; }
        public string Source { get; init; } = "HID";
        public string? Slot { get; init; }
        public string Key => Source+"|"+Name+"|"+Slot;
        public bool Charging { get; init; }
        public bool Approximate { get; init; }
        public int? Stage { get; init; }
        public string Label => (LastSeen.HasValue?"◷ ":"")+(Charging?"⚡":"")+(Stage is int n ? $"{n}/3" : (Approximate?"≈":"")+"%"+Percent);
    }

    private const string Level = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private const string Connected = "{83DA6326-97A6-4088-9453-A1923F573B29} 15";
    private const int Low = 15;
    private static readonly HashSet<string> Warned = new();

    public static Task<List<Device>> ReadAsync() => PeripheralPower.Read();
    internal static async Task<List<Device>> WindowsAsync()
    {
        try
        {
            var found = await DeviceInformation.FindAllAsync("", new[] { Level, Connected }, DeviceInformationKind.Device);
            var devices = Pick(found.Select(d => (d.Name, d.Properties.GetValueOrDefault(Level), d.Properties.GetValueOrDefault(Connected))));

            return devices;
        }
        catch (Exception ex)
        {
            Logger.Error("Aygıt pilleri okunamadı", ex);
            return new List<Device>();
        }
    }

    /// <summary>Bağlı olmayanlar elenir; bir aygıt birkaç profil olarak görünürse bir kez listelenir.</summary>
    internal static List<Device> Pick(IEnumerable<(string Name, object? Level, object? Connected)> found) => found
        .Where(d => d.Level is byte and <= 100 && d.Connected is not false)
        .Select(d => new Device(d.Name.Replace(" Hands-Free AG", "").Replace(" Hands-Free", "").Trim(), (byte)d.Level!){Source="Windows"})
        .GroupBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
        .Select(g => g.First())
        .ToList();

    /// <summary>Pili azalan aygıtı bir kez bildirir; doldurulunca yeniden uyarabilir.</summary>
    public static async Task WarnLowAsync(AppSettings settings)
    {
        var devices=await ReadAsync();
        if (settings.EarbudScan) devices.AddRange(await PeripheralPower.Earbuds());
        if (System.Windows.Application.Current?.Dispatcher.HasShutdownStarted!=false) return;
        foreach (var device in devices)
        {
            if (device.LastSeen.HasValue || !settings.PeripheralAlerts || settings.HiddenPeripherals.Contains(device.Key)) continue;
            int threshold=settings.PeripheralLow.GetValueOrDefault(device.Key,Low);
            if (threshold<=0) continue;
            if (device.Charging || device.Percent > threshold + 10) Warned.Remove(device.Key);
            else if (device.Percent <= threshold && Warned.Add(device.Key))
                ToastWindow.Show(L.T("Pil azalıyor")+" · "+settings.PeripheralNames.GetValueOrDefault(device.Key,device.Name)+" "+device.Label,PeripheralPower.Details(device));
        }
    }
}

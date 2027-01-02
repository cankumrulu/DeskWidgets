using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using DeskWidgets.Core;
using Device=DeskWidgets.Tools.DeviceBattery.Device;

namespace DeskWidgets.Tools;

internal static class PeripheralPower
{
    private static readonly object Gate=new();
    private static Task<List<Device>>? _pending;
    private static long _until;
    private static readonly Dictionary<string,(Device Item,DateTime Seen)> Last=new();
    internal static (Device Item,DateTime Seen)[] Missing(List<Device> current)
    {
        lock (Gate) return Last.Values.Where(v=>!current.Any(d=>d.Key==v.Item.Key || d.Name==v.Item.Name))
            .OrderByDescending(v=>v.Seen).Take(12).ToArray();
    }
    private static readonly Dictionary<string,List<(DateTime Time,int Level)>> History=new(StringComparer.OrdinalIgnoreCase);

    internal static (DateTime Time,int Level)[] Samples(string key)
    {
        lock (Gate) return History.TryGetValue(key,out var list) ? list.ToArray() : [];
    }

    internal static async Task<List<Device>> Read(bool force=false)
    {
        Task<List<Device>> task;
        lock (Gate)
        {
            if (_pending==null || (_pending.IsCompleted && (force || Environment.TickCount64>=_until)))
                _pending=Task.Run(Scan);
            task=_pending;
        }
        return new List<Device>(await task);
    }

    private static Task<List<Device>>? _buds;
    private static long _budsUntil;
    public static Task<List<Device>> Earbuds(bool force=false)
    {
        lock (Gate)
        {
            if (_buds==null || _buds.IsCompleted && (force || Environment.TickCount64>=_budsUntil))
            {
                _budsUntil=Environment.TickCount64+90000;
                _buds=Task.Run(async ()=>{
                    try { return await EarbudBattery.Scan(); }
                    catch (Exception ex) { Logger.Error("Bluetooth",ex); return new List<Device>(); }
                });
            }
            return _buds;
        }
    }

    private static async Task<List<Device>> Scan()
    {
        async Task<List<Device>> Safe(Func<Task<List<Device>>> read)
        {
            try { return await read(); }
            catch (Exception ex) { Logger.Error("Pil kaynağı okunamadı",ex); return []; }
        }
        var receivers=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hid=Safe(()=>HidBattery.ReadAsync(receivers));
        var windows=await Safe(DeviceBattery.WindowsAsync);
        var ble=await Safe(()=>Bluetooth(windows));
        var controllers=await Safe(()=>Task.FromResult(XInput()));
        var result=Merge((await hid).Concat(windows).Concat(ble).Concat(controllers));
        lock (Gate)
        {
            RestoreSleeping(result,receivers,Last);
            _until=Environment.TickCount64+(result.Any(d=>d.LastSeen.HasValue)?10000:90000);
            var now=DateTime.UtcNow;
            foreach (var item in result.Where(d=>!d.LastSeen.HasValue))
            {
                if (Last.Count>=64 && !Last.ContainsKey(item.Key)) Last.Remove(Last.MinBy(pair=>pair.Value.Seen).Key);
                Last[item.Key]=(item,now.ToLocalTime());
            }
            foreach (var item in result.Where(d=>d.Stage==null && !d.LastSeen.HasValue))
            {
                if (!History.TryGetValue(item.Key,out var list))
                {
                    if (History.Count>=64) History.Remove(History.MinBy(pair=>pair.Value[^1].Time).Key);
                    History[item.Key]=list=new();
                }
                if (item.Charging || list.Count>0 && (now-list[^1].Time>TimeSpan.FromMinutes(25) || item.Percent>list[^1].Level)) list.Clear();
                if (list.Count==0 || list[^1].Level!=item.Percent || now-list[^1].Time>=TimeSpan.FromMinutes(2))
                    list.Add((now,item.Percent));
                if (list.Count>96) list.RemoveAt(0);
            }
        }
        return result;
    }

    internal static void RestoreSleeping(List<Device> result, HashSet<string> receivers,
        Dictionary<string,(Device Item,DateTime Seen)> previous)
    {
        foreach (var (key,entry) in previous.ToArray())
        {
            if (entry.Item.Receiver is not string path) continue;
            if (!receivers.Contains(path)) previous.Remove(key);
            else if (!result.Any(d=>d.Key==key || d.Name.Equals(entry.Item.Name,StringComparison.OrdinalIgnoreCase)))
                result.Add(entry.Item with { LastSeen=entry.Seen });
        }
    }

    internal static List<Device> Merge(IEnumerable<Device> readings)
    {
        var result=new List<Device>();
        foreach (var d in readings.Where(d=>d.Percent is >=0 and <=100))
        {
            if (result.Any(r=>r.Key.Equals(d.Key,StringComparison.OrdinalIgnoreCase) ||
                (r.Source!=d.Source && r.Name.Equals(d.Name,StringComparison.OrdinalIgnoreCase)))) continue;
            result.Add(d);
        }
        return result;
    }

    internal static int Estimate(int start,int end,TimeSpan elapsed)
    {
        if (start-end<5 || elapsed.TotalMinutes<30 || end<=0) return 0;
        return (int)Math.Min(604800,elapsed.TotalSeconds*end/(start-end));
    }

    internal static string Details(Device d)
    {
        string text=d.Name+" · "+d.Source;
        if (d.LastSeen is DateTime seen) return text+" · "+L.T("Son görülen")+" "+seen.ToString("g");
        if (d.Charging) return text+" ⚡";
        lock (Gate)
        {
            if (d.Stage!=null || !History.TryGetValue(d.Key,out var samples) || samples.Count<2) return text;
            var seconds=Estimate(samples[0].Level,d.Percent,samples[^1].Time-samples[0].Time);
            text+="\n"+string.Join(" → ",samples.Select(s=>s.Level).Distinct().TakeLast(6).Select(n=>n+"%"));
            return seconds>0 ? text+"\n"+L.T("Tahmini süre")+" ≈ "+ScreenTime.Format(seconds):text;
        }
    }

    private static async Task<List<Device>> Bluetooth(List<Device> known)
    {
        var devices=await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected));
        var result=new List<Device>();
        foreach (var info in devices.Where(i=>i.Pairing.IsPaired && !string.IsNullOrWhiteSpace(i.Name)))
        {
            if (known.Any(d=>d.Name.Equals(info.Name,StringComparison.OrdinalIgnoreCase))) continue;
            try
            {
                using var timeout=new CancellationTokenSource(2500);
                using var device=await BluetoothLEDevice.FromIdAsync(info.Id).AsTask(timeout.Token);
                if (device?.ConnectionStatus!=BluetoothConnectionStatus.Connected) continue;
                var services=await device.GetGattServicesForUuidAsync(GattServiceUuids.Battery).AsTask(timeout.Token);
                try
                {
                    foreach (var service in services.Services)
                    {
                        var chars=await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel).AsTask(timeout.Token);
                        foreach (var c in chars.Characteristics)
                        {
                            if (!c.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read)) continue;
                            var value=await c.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(timeout.Token);
                            if (value.Status!=GattCommunicationStatus.Success || value.Value.Length!=1) continue;
                            using var reader=Windows.Storage.Streams.DataReader.FromBuffer(value.Value);
                            int level=reader.ReadByte();
                            if (level<=100) result.Add(new Device(info.Name,level){Source="Bluetooth LE"});
                        }
                    }
                }
                finally { foreach (var service in services.Services) service.Dispose(); }
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or OperationCanceledException or InvalidOperationException) { }
        }
        return result;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetBatteryInformation(uint index,byte type,out ushort state);
    internal static Device? Xbox(uint index,int type,int level) =>
        type is 2 or 3 or 255 && level is >=0 and <=3 ?
        new Device($"XInput {index+1}",level*100/3){Source="XInput",Stage=level} : null;
    private static List<Device> XInput()
    {
        var result=new List<Device>();
        for (uint i=0;i<4;i++)
            if (XInputGetBatteryInformation(i,0,out var raw)==0 && Xbox(i,raw&255,raw>>8) is {} pad) result.Add(pad);
        return result;
    }
}

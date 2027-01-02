using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;
using Device=DeskWidgets.Tools.DeviceBattery.Device;

namespace DeskWidgets.Tools;

// Optional on-demand scans only. Never pair or identify a headset just by proximity.
internal static class EarbudBattery
{
    internal static List<Device> Apple(string name,byte[] bytes)
    {
        if (bytes.Length<27 || bytes[0]!=7 || bytes[1]!=25 || bytes[2]!=1) return [];
        bool left=(bytes[5]&32)!=0;
        var result=new List<Device>();
        void Part(string side,int level,int charging)
        {
            if (level<=10) result.Add(new Device(name+" · "+side,level*10)
                {Source="Apple BLE",Charging=(bytes[7]&(16*charging))!=0,Approximate=true});
        }
        Part(left?"L":"R",bytes[6]&15,1);
        Part(left?"R":"L",bytes[6]>>4,2);
        Part("▣",bytes[7]&15,4);
        return result;
    }

    internal static List<Device> Samsung(string name,byte[] data)
    {
        for (int i=0;i+6<data.Length;i++)
        {
            bool old=data[i]==0xFE;
            if (!old && data[i]!=0xFD) continue;
            int n=old?data[i+2]:(data[i+1]|data[i+2]<<8)&1023;
            if (n<6 || i+n+3>=data.Length || data[i+n+3]!=(old?0xEE:0xDD) ||
                (!old && (data[i+2]&32)!=0)) continue;
            int offset=data[i+3] switch {0x60=>1,0x61=>2,_=>0};
            if (offset==0 || n<offset+5) continue;
            ushort crc=0;
            for (int k=i+3;k<i+n+1;k++)
            {
                crc^=(ushort)(data[k]<<8);
                for(int bit=0;bit<8;bit++) crc=(ushort)((crc<<1)^((crc&32768)!=0?0x1021:0));
            }
            if (BitConverter.ToUInt16(data,i+n+1)!=crc) continue;
            var result=new List<Device>();
            void Part(int index,string side)
            {
                if (index<n-3 && data[i+4+index] is >0 and <=100 and var value)
                    result.Add(new Device(name+" · "+side,value){Source="Samsung RFCOMM"});
            }
            Part(offset,"L");
            Part(offset+1,"R");
            if (!old) Part(offset+5,"▣");
            if (result.Count!=0) return result;
        }
        return [];
    }

    internal static async Task<List<Device>> Scan()
    {
        var result=new List<Device>();
        var connected=await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected));
        foreach (var info in connected.Where(i=>i.Pairing.IsPaired))
        {
            string name=info.Name;
            bool apple=name.Contains("AirPods",StringComparison.OrdinalIgnoreCase);
            if (!apple && !name.Contains("Galaxy Buds",StringComparison.OrdinalIgnoreCase)) continue;
            using var limit=new CancellationTokenSource(3500);
            try
            {
                using var device=await BluetoothDevice.FromIdAsync(info.Id).AsTask(limit.Token);
                if (device==null || device.ConnectionStatus!=BluetoothConnectionStatus.Connected) continue;
                if (apple)
                {
                    var address=device.BluetoothAddress;
                    var signal=new TaskCompletionSource<List<Device>>(TaskCreationOptions.RunContinuationsAsynchronously);
                    var watcher=new BluetoothLEAdvertisementWatcher();
                    void Received(BluetoothLEAdvertisementWatcher sender,BluetoothLEAdvertisementReceivedEventArgs e)
                    {
                        if (e.BluetoothAddress!=address) return;
                        foreach (var entry in e.Advertisement.ManufacturerData.Where(x=>x.CompanyId==76 && x.Data.Length==27))
                        {
                            using var reader=DataReader.FromBuffer(entry.Data);
                            var buffer=new byte[27];
                            reader.ReadBytes(buffer);
                            var parts=Apple(name,buffer);
                            if (parts.Count>0) signal.TrySetResult(parts);
                        }
                    }
                    watcher.Received+=Received;
                    try { watcher.Start(); result.AddRange(await signal.Task.WaitAsync(limit.Token)); }
                    finally { watcher.Received-=Received; watcher.Stop(); }
                    continue;
                }
                var services=await device.GetRfcommServicesAsync().AsTask(limit.Token);
                try
                {
                    foreach (var service in services.Services)
                    {
                        if (service.ServiceId.Uuid.ToString() is not ("2e73a4ad-332d-41fc-90e2-16bef06523f2" or "00001101-0000-1000-8000-00805f9b34fb" or "00001102-0000-1000-8000-00805f9b34fd")) continue;
                        using var socket=new StreamSocket();
                        await socket.ConnectAsync(service.ConnectionHostName,service.ConnectionServiceName).AsTask(limit.Token);
                        using var input=socket.InputStream.AsStreamForRead();
                        var buf=new byte[2048];
                        int total=0;
                        while (total<buf.Length)
                        {
                            int read=await input.ReadAsync(buf.AsMemory(total),limit.Token);
                            if (read==0) break;
                            total+=read;
                            var parts=Samsung(name,buf[..total]);
                            if (parts.Count>0) { result.AddRange(parts); break; }
                        }
                        break;
                    }
                }
                finally { foreach (var s in services.Services) s.Dispose(); }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* optional service unavailable */ }
        }
        return result;
    }
}

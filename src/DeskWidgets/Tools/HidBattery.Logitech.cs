using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DeskWidgets.Tools;

/// <summary>
/// Logitech HID++ 2.0: her özelliğin aygıttaki sırası önce kök özellikten sorulur, sonra pil ve ad okunur.
/// Uzun (20 baytlık) raporlar kullanılır.
/// </summary>
internal static partial class HidBattery
{
    private const byte SoftwareId = 0x0A; // Yanıtı diğer programlarınkinden ayırır.

    private static void Logitech(string path, SafeFileHandle info,List<DeviceBattery.Device> result)
    {
        using var channel = Channel(path);
        if (channel is null) return;
        byte[]? Send(byte[] request) => channel.Exchange(request, reply => Answers(request, reply), 250);

        var name=ProductName(info);
        if (LogitechDevice(255,Send,name) is {} direct)
        {
            result.Add(direct);
            if (!name.Contains("Receiver",StringComparison.OrdinalIgnoreCase)) return;
        }
        for (byte index=1;index<=6;index++)
            if (LogitechDevice(index,Send,name) is {} device)
                result.Add(device with {Slot=index.ToString()});
    }

    private static bool Answers(byte[] request, byte[] reply) =>
        reply[0] == 0x11 && reply[1] == request[1] &&
        (reply[2] == request[2] && reply[3] == request[3] || reply[2] == 0xFF && reply[3] == request[2] && reply[4] == request[3]);

    /// <summary><paramref name="send"/> isteğe uyan yanıtı verir; yanıt yoksa null.</summary>
    internal static DeviceBattery.Device? LogitechDevice(byte index, Func<byte[], byte[]?> send, string fallback)
    {
        byte[]? Call(byte feature, byte function, params byte[] arguments)
        {
            var request = new byte[20];
            (request[0], request[1], request[2], request[3]) = (0x11, index, feature, (byte)(function << 4 | SoftwareId));
            arguments.CopyTo(request, 4);
            var reply = send(request);
            return reply is not {Length:20} || reply[2] == 0xFF ? null : reply; // 0xFF: hata yanıtı.
        }
        byte Find(int id) => Call(0, 0, (byte)(id >> 8), (byte)id)?[4] ?? 0;

        int? percent = null;
        bool charging=false, approximate=false;
        var root=Call(0,0,0x10,4);
        if (root==null) return null;
        if (root[4]>0 && Call(root[4],1) is {} state)
        {
            percent=state[4];
            charging=state[6] is >=1 and <=3;
        }
        else if (Find(0x1000) is var level and > 0 && Call(level,0) is {} legacy)
        {
            percent=legacy[4];
            charging=legacy[6] is >=1 and <=4;
        }
        else
        {
            byte feature=Find(0x1001);
            bool adc=feature==0;
            if (adc) feature=Find(0x1F20);
            if (feature==0 || Call(feature,0) is not {} read) return null;
            int mv=read[4]<<8 | read[5];
            if (mv is <2800 or >4500) return null;
            charging=adc ? read[6]==3 : (read[6]&128)!=0;
            percent=FromVoltage(mv);
            approximate=true;
        }
        if (percent is not (> 0 and <= 100)) return null;

        var name = new StringBuilder();
        if (Find(0x0005) is var naming and > 0 && Call(naming, 0)?[4] is { } length)
            while (name.Length < length && Call(naming, 1, (byte)name.Length) is { } part && part[4] != 0)
                name.Append(Encoding.ASCII.GetString(part, 4, Math.Min(16, length - name.Length)).TrimEnd('\0'));
        return new DeviceBattery.Device(name.Length > 0 ? name.ToString() : fallback, percent.Value){Source="HID++",Charging=charging,Approximate=approximate};
    }

    /// <summary>Yalnızca gerilim veren modeller için yaklaşık doluluk (3,5 V boş, 4,2 V dolu).</summary>
    internal static int FromVoltage(int millivolts) => Math.Clamp((millivolts - 3500) * 100 / 700, 1, 100);
}

using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Windows.Devices.Enumeration;

namespace DeskWidgets.Tools;

/// <summary>
/// USB alıcılı aygıtlar pilini Windows'a bildirmez; doğrudan aygıttan sorulur. Yalnızca okur, hiçbir ayarı değiştirmez.
/// Standart HID pil alanı (her marka), Logitech HID++ 2.0 ve Razer.
/// Razer fare/klavye: 90 baytlık özellik raporu (komut sınıfı 0x07, kimlik 0x80).
/// BlackShark V2 HyperSpeed: 64 baytlık satıcı raporu (komut 0x21); biçim topluluk çözümlemesinden:
/// github.com/justik13/razer-blackshark-v2-hyperspeed-webhid
/// </summary>
internal static partial class HidBattery
{
    private const string HidInterfaces = "System.Devices.InterfaceClassGuid:=\"{4D1E55B2-F16F-11CF-88CB-001111000030}\" AND System.Devices.InterfaceEnabled:=System.StructuredQueryType.Boolean#True";
    private const int RazerLength = 91; // Rapor kimliği (0) + 90 bayt.

    internal readonly record struct Caps(int Usage, int Page, int Input, int Output, int Feature);

    public static Task<List<DeviceBattery.Device>> ReadAsync() => ReadAsync(null);

    internal static async Task<List<DeviceBattery.Device>> ReadAsync(HashSet<string>? receivers)
    {
        var found = await DeviceInformation.FindAllAsync(HidInterfaces);
        var paths = found.Select(d => d.Id).ToList();
        receivers?.UnionWith(paths);
        // Yanıtlar onlarca milisaniye sürer; arayüzü bekletmesin.
        return await Task.Run(() =>
        {
            var result=new List<DeviceBattery.Device>();
            foreach (var path in paths)
                if (Query(path,result) is {} item) result.Add(item);
            return result.DistinctBy(d=>d.Key).ToList();
        });
    }

    private static DeviceBattery.Device? Query(string path,List<DeviceBattery.Device> result)
    {
        try
        {
            // Erişim istemeden açılır; Windows'un sahiplendiği fare arayüzünde de özellik raporuna izin verir.
            using var handle = Open(path, 0, 0);
            if (handle.IsInvalid || !HidD_GetPreparsedData(handle, out var data)) return null;
            try
            {
                var raw = new ushort[32]; // HIDP_CAPS
                if (HidP_GetCaps(data, raw) != Success) return null;
                var caps = new Caps(raw[0], raw[1], raw[2], raw[3], raw[4]);
                bool Has(string part) => path.Contains(part, StringComparison.OrdinalIgnoreCase);
                if (Has("VID_1532"))
                {
                    if (caps.Feature == RazerLength)
                    {
                        var mouseLevel = Razer(handle, Has("PID_00B8"));
                        return mouseLevel != null && caps.Page == 1 && caps.Usage == 2
                            ? mouseLevel with { Receiver = path } : mouseLevel;
                    }
                    // Yalnızca denenen alıcı ve onun satıcı kanalı.
                    if (Has("PID_0565") && caps.Page == 0xFF14) return RazerHeadset(path, handle);
                }
                if (Has("VID_046D") && caps.Page >= 0xFF00 && caps is { Input: 20, Output: 20 }) { Logitech(path, handle,result); return null; }
                if (Vendor(path,handle,caps) is {} reading) return reading;
                return Standard(handle, data, caps);
            }
            finally { HidD_FreePreparsedData(data); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { return null; }
    }

    // ---- Standart HID ----

    /// <summary>"Battery Strength" (0x06/0x20) ya da pil sayfasındaki doluluk (0x85/0x65) alanı olan her aygıt.</summary>
    private static DeviceBattery.Device? Standard(SafeFileHandle handle, nint data, Caps caps)
    {
        foreach (var (page, usage) in new (ushort, ushort)[] { (0x06, 0x20), (0x85, 0x65) })
            foreach (var (type, length) in new[] { (0, caps.Input), (2, caps.Feature) })
            {
                if (length == 0) continue;
                var field = new byte[72]; // HIDP_VALUE_CAPS
                ushort count = 1;
                if (HidP_GetSpecificValueCaps(type, page, 0, usage, field, ref count, data) != Success || count == 0) continue;
                var report = new byte[length];
                report[0] = field[2]; // rapor kimliği
                if (!(type == 0 ? HidD_GetInputReport(handle, report, length) : HidD_GetFeature(handle, report, length))) continue;
                if (HidP_GetUsageValue(type, page, 0, usage, out uint value, data, report, length) != Success) continue;
                if (Scale((int)value, BitConverter.ToInt32(field, 40), BitConverter.ToInt32(field, 44)) is { } percent)
                    return new DeviceBattery.Device(ProductName(handle), percent);
            }
        return null;
    }

    /// <summary>Aygıtın kendi aralığını yüzdeye çevirir; sıfır "henüz bilinmiyor" sayılır.</summary>
    internal static int? Scale(int value, int min, int max) =>
        max > min && value > min && value <= max ? (int)Math.Round(100.0 * (value - min) / (max - min)) : null;

    // ---- Razer ----

    private static DeviceBattery.Device? Razer(SafeFileHandle handle, bool viperV3HyperSpeed)
    {
        // İşlem kimliği modele göre değişir.
        foreach (byte transaction in new byte[] { 0x1F, 0x3F, 0xFF })
        {
            if (!HidD_SetFeature(handle, RazerRequest(transaction), RazerLength)) return null;
            var answer = new byte[RazerLength];
            for (int attempt = 0; attempt < 3; attempt++)
            {
                Thread.Sleep(60);
                if (!HidD_GetFeature(handle, answer, RazerLength)) return null;
                if (answer[1] != 0x01) break; // 0x01: aygıt meşgul.
            }
            if (RazerPercent(answer, viperV3HyperSpeed) is { } percent)
                return new DeviceBattery.Device(ProductName(handle), percent);
        }
        return null;
    }

    internal static byte[] RazerRequest(byte transaction)
    {
        var report = new byte[RazerLength];
        report[2] = transaction;
        report[6] = 2;    // veri uzunluğu
        report[7] = 0x07; // güç
        report[8] = 0x80; // pil düzeyi
        for (int i = 3; i < 89; i++) report[89] ^= report[i];
        return report;
    }

    /// <summary>Başarılı yanıtta düzey 0–255'tir; uyuyan ya da desteklemeyen aygıtta null.</summary>
    internal static int? RazerPercent(byte[] answer, bool viperV3HyperSpeed = false) =>
        answer.Length == RazerLength && answer[1] == 0x02 && answer[7] == 0x07 && answer[8] == 0x80 && answer[10] > 0
            // Viper V3 HyperSpeed (1532:00B8): Synapse 4 shows 68% for 175/255.
            ? (viperV3HyperSpeed ? answer[10] * 100 / 255 : (int)Math.Round(answer[10] / 2.55)) : null;

    private static DeviceBattery.Device? RazerHeadset(string path, SafeFileHandle info)
    {
        const byte sequence = 0x60;
        using var channel = Channel(path);
        // Kulaklık kapalıyken alıcı yanıt vermez.
        var answer = channel?.Exchange(HeadsetRequest(sequence), reply => HeadsetPercent(reply, sequence) is not null, 700);
        return answer is null ? null : new DeviceBattery.Device(ProductName(info), HeadsetPercent(answer, sequence)!.Value);
    }

    internal static byte[] HeadsetRequest(byte sequence)
    {
        var report = new byte[64];
        report[0] = 0x02;  // rapor kimliği
        report[2] = sequence;
        report[6] = 0x04;
        report[9] = 0x80;  // alıcı
        report[10] = 0x21; // pil düzeyi (oku)
        for (int i = 0; i < 62; i++) report[62] ^= report[i];
        return report;
    }

    internal static int? HeadsetPercent(byte[] answer, byte sequence) =>
        answer.Length == 64 && answer[2] == sequence && answer[10] == 0x21 && answer[11] == 1 && answer[12] >= 1 && answer[13] is > 0 and <= 100
            ? answer[13] : null;

    // ---- HID bağlantısı ----

    private const int Success = 0x00110000;

    private static SafeFileHandle Open(string path, uint access, uint flags) => CreateFile(path, access, 3, 0, 3, flags, 0);

    private static string ProductName(SafeFileHandle handle)
    {
        var name = new byte[256];
        return HidD_GetProductString(handle, name, name.Length) ? Encoding.Unicode.GetString(name).Split('\0')[0] : "HID";
    }

    /// <summary>Soru-yanıt kanalı; okuma-yazma ve zaman aşımı için örtüşmeli açılır. Açılamazsa null.</summary>
    private static Link? Channel(string path)
    {
        var handle = Open(path, 0xC0000000, 0x40000000);
        if (!handle.IsInvalid) return new Link(new FileStream(handle, FileAccess.ReadWrite, 0, isAsync: true));
        handle.Dispose();
        return null;
    }

    private sealed class Link(FileStream stream) : IDisposable
    {
        /// <summary>İsteği yazar; uyan yanıtı bekler (araya başka bildirimler girebilir). Süre dolunca null.</summary>
        public byte[]? Exchange(byte[] request, Func<byte[], bool> matches, int milliseconds,int inputLength=0)
        {
            using var limit = new CancellationTokenSource(milliseconds);
            try
            {
                stream.WriteAsync(request, limit.Token).AsTask().GetAwaiter().GetResult();
                var answer = new byte[inputLength==0?request.Length:inputLength];
                do { if (stream.ReadAsync(answer.AsMemory(),limit.Token).AsTask().GetAwaiter().GetResult()!=answer.Length) return null; }
                while (!matches(answer));
                return answer;
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException) { return null; }
        }

        public void Dispose() => stream.Dispose();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("hid.dll")] private static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] report, int length);
    [DllImport("hid.dll")] private static extern bool HidD_GetFeature(SafeFileHandle handle, byte[] report, int length);
    [DllImport("hid.dll")] private static extern bool HidD_GetInputReport(SafeFileHandle handle, byte[] report, int length);
    [DllImport("hid.dll")] private static extern bool HidD_GetProductString(SafeFileHandle handle, byte[] buffer, int length);
    [DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out nint data);
    [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(nint data);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(nint data, ushort[] caps);
    [DllImport("hid.dll")] private static extern int HidP_GetSpecificValueCaps(int type, ushort page, ushort link, ushort usage, byte[] caps, ref ushort count, nint data);
    [DllImport("hid.dll")] private static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint value, nint data, byte[] report, int length);
}

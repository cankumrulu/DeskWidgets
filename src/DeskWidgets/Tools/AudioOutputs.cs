using System.Runtime.InteropServices;
using DeskWidgets.Core;
using NAudio.CoreAudioApi;

namespace DeskWidgets.Tools;

/// <summary>Ses çıkış aygıtları: listele ve varsayılanı değiştir.</summary>
public static class AudioOutputs
{
    public sealed record Output(string Id, string Name, bool Current);

    public static IReadOnlyList<Output> List(bool input = false)
    {
        var outputs = new List<Output>();
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string current = "";
            var flow = input ? DataFlow.Capture : DataFlow.Render;
            using (var device = enumerator.GetDefaultAudioEndpoint(flow, input ? Role.Communications : Role.Multimedia)) current = device.ID;
            foreach (var device in enumerator.EnumerateAudioEndPoints(flow, DeviceState.Active))
                using (device) outputs.Add(new Output(device.ID, device.FriendlyName, device.ID == current));
        }
        catch (COMException ex) { Logger.Error("Ses çıkışları okunamadı", ex); }
        return outputs;
    }

    /// <summary>
    /// Windows'un bu iş için belgelenmiş bir yolu yok; ses denetim masasının kullandığı arayüz çağrılır.
    /// Başarısız olursa false döner.
    /// </summary>
    public static bool SetDefault(string id)
    {
        try
        {
            var config = (IPolicyConfig)new PolicyConfigClient();
            try
            {
                // Konsol, ortam ve iletişim rolleri birlikte değişir; Windows'un seçimiyle aynı davranış.
                for (int role = 0; role < 3; role++)
                    if (config.SetDefaultEndpoint(id, role) != 0) return false;
                return true;
            }
            finally { Marshal.ReleaseComObject(config); }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Logger.Error("Ses çıkışı değiştirilemedi", ex);
            return false;
        }
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClient { }

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        // Kullanılmayan on yöntem; yalnızca sıraları önemli.
        void Unused1(); void Unused2(); void Unused3(); void Unused4(); void Unused5();
        void Unused6(); void Unused7(); void Unused8(); void Unused9(); void Unused10();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}

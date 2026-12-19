using System.Runtime.InteropServices;
using DeskWidgets.Core;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using Windows.Devices.Radios;

namespace DeskWidgets.Tools;

/// <summary>Parlaklık, mikrofon, koyu mod, telsizler (uçak modu) ve canlı altyazı.</summary>
public static class SystemControls
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>0–100. Desteklenmiyorsa (çoğu harici monitör) null. Yavaş olabilir; arka planda çağır.</summary>
    public static int? GetBrightness()
    {
        try
        {
            foreach (dynamic monitor in Wmi().ExecQuery("SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                return (int)monitor.Properties_.Item("CurrentBrightness").Value;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            // Bu ekranda parlaklık yazılımla ayarlanamıyor.
        }
        return null;
    }

    /// <summary>
    /// Parlaklığı ayarlar. Güç planı API'si kullanılır (Windows'un kendi parlaklık çubuğunun yaptığı gibi): WMI'nin
    /// WmiSetBrightness yöntemi bir işlemde yalnızca ilk çağrıda çalışıyor, sonrakileri sessizce yok sayıyor.
    /// </summary>
    public static void SetBrightness(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        lock (BrightnessLock)
        {
            if (SetBrightnessViaPowerPlan(percent)) return;
            try
            {
                foreach (dynamic monitor in Wmi().ExecQuery("SELECT * FROM WmiMonitorBrightnessMethods"))
                    monitor.WmiSetBrightness(1, percent);
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                Logger.Error("Parlaklık ayarlanamadı", ex);
            }
        }
    }

    private static readonly object BrightnessLock = new();
    private static readonly Guid VideoSubgroup = new("7516b95f-f776-4464-8c53-06167f40cc99");
    private static readonly Guid BrightnessSetting = new("aded5e82-b909-4619-9949-f5d71dac0bcb");

    private static bool SetBrightnessViaPowerPlan(int percent)
    {
        IntPtr schemePtr = IntPtr.Zero;
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out schemePtr) != 0 || schemePtr == IntPtr.Zero) return false;
            var scheme = Marshal.PtrToStructure<Guid>(schemePtr);
            var subgroup = VideoSubgroup;
            var setting = BrightnessSetting;
            // Pilde ve prizde ayrı değerler var; hangisinde olunduğu fark etmesin diye ikisi de yazılır.
            if (PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, (uint)percent) != 0) return false;
            if (PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, (uint)percent) != 0) return false;
            return PowerSetActiveScheme(IntPtr.Zero, ref scheme) == 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            Logger.Error("Güç planı API'si kullanılamadı", ex);
            return false;
        }
        finally
        {
            if (schemePtr != IntPtr.Zero) LocalFree(schemePtr);
        }
    }

    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid subgroup, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid subgroup, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);

    private static dynamic Wmi()
    {
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator")!)!;
        return locator.ConnectServer(".", @"root\wmi");
    }

    /// <summary>Varsayılan mikrofon kapalı mı? Mikrofon yoksa null.</summary>
    public static bool? MicrophoneMuted() => Microphone(volume => volume.Mute);

    public static void ToggleMicrophone() => Microphone(volume => volume.Mute = !volume.Mute);

    private static bool? Microphone(Func<AudioEndpointVolume, bool> action)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            return action(device.AudioEndpointVolume);
        }
        catch (COMException)
        {
            return null;
        }
    }

    public static bool DarkMode
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Personalize);
            return key?.GetValue("AppsUseLightTheme") is 0;
        }
        set
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Personalize))
            {
                int light = value ? 0 : 1;
                key.SetValue("AppsUseLightTheme", light, RegistryValueKind.DWord);
                key.SetValue("SystemUsesLightTheme", light, RegistryValueKind.DWord);
            }
            // Açık uygulamalar temayı yeniden okusun. Yanıt vermeyen pencere bizi bekletmesin.
            SendNotifyMessage(new IntPtr(0xFFFF), 0x001A, IntPtr.Zero, "ImmersiveColorSet");
        }
    }

    private static readonly RadioKind[] FlightKinds = { RadioKind.WiFi, RadioKind.Bluetooth, RadioKind.MobileBroadband, RadioKind.FM };

    /// <summary>
    /// Uçak modu: tüm telsizler (Wi-Fi, Bluetooth, hücresel) kapalı mı. Telsiz yoksa ya da erişim verilmediyse null.
    /// Windows'un kendi uçak modu düğmesinden bağımsız çalışır; aynı telsizleri kapatıp açar.
    /// </summary>
    public static async Task<bool?> AirplaneModeAsync()
    {
        var radios = await FlightRadiosAsync();
        return radios is { Count: > 0 } ? radios.All(r => r.State != RadioState.On) : null;
    }

    public static async Task SetAirplaneModeAsync(bool on)
    {
        foreach (var radio in await FlightRadiosAsync() ?? new List<Radio>())
        {
            try
            {
                await radio.SetStateAsync(on ? RadioState.Off : RadioState.On);
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
            {
                Logger.Error($"Telsiz durumu değiştirilemedi: {radio.Name}", ex);
            }
        }
    }

    /// <summary>Tek bir telsizin (Wi-Fi, Bluetooth) açık olup olmadığı; telsiz ya da erişim yoksa null.</summary>
    public static async Task<bool?> RadioOnAsync(RadioKind kind)
    {
        var radios = (await FlightRadiosAsync())?.Where(r => r.Kind == kind).ToList();
        return radios is { Count: > 0 } ? radios.Any(r => r.State == RadioState.On) : null;
    }

    public static async Task SetRadioAsync(RadioKind kind, bool on)
    {
        foreach (var radio in (await FlightRadiosAsync() ?? new List<Radio>()).Where(r => r.Kind == kind))
        {
            try
            {
                await radio.SetStateAsync(on ? RadioState.On : RadioState.Off);
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
            {
                Logger.Error($"Telsiz durumu değiştirilemedi: {radio.Name}", ex);
            }
        }
    }

    /// <summary>Varsayılan ses çıkışının adı (ör. "Realtek Audio"); bulunamazsa null.</summary>
    public static string? OutputDeviceName()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var name = device.FriendlyName;
            // "Hoparlör (Realtek Audio)" → "Realtek Audio"
            int open = name.IndexOf('('), close = name.LastIndexOf(')'); // "Realtek(R) Audio" gibi iç içe parantezler için ilk ve son
            return open >= 0 && close > open ? name[(open + 1)..close] : name;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static async Task<List<Radio>?> FlightRadiosAsync()
    {
        try
        {
            if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return null;
            return (await Radio.GetRadiosAsync()).Where(r => FlightKinds.Contains(r.Kind)).ToList();
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            Logger.Error("Telsizlere erişilemedi", ex);
            return null;
        }
    }

    /// <summary>Win+Ctrl+L: Windows 11'in canlı altyazısını açar/kapatır.</summary>
    public static void ToggleLiveCaptions()
    {
        const byte windows = 0x5B, control = 0x11, l = 0x4C;
        const uint keyUp = 0x2;
        keybd_event(windows, 0, 0, UIntPtr.Zero);
        keybd_event(control, 0, 0, UIntPtr.Zero);
        keybd_event(l, 0, 0, UIntPtr.Zero);
        keybd_event(l, 0, keyUp, UIntPtr.Zero);
        keybd_event(control, 0, keyUp, UIntPtr.Zero);
        keybd_event(windows, 0, keyUp, UIntPtr.Zero);
    }

    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SendNotifyMessage(IntPtr window, int message, IntPtr wParam, string lParam);
}

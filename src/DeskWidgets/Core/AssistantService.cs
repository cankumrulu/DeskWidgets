using System.Runtime.InteropServices;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

/// <summary>Arka planda hatırlatıcıları, mola/su uyarılarını, pil durumunu ve "uyanık tut"u yönetir.</summary>
public sealed class AssistantService : IDisposable
{
    public const int BreakMinutes = 45;
    public const int WaterMinutes = 60;
    private const int LowBatteryPercent = 20;

    private readonly WidgetManager _manager;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private DateTime _lastTick = DateTime.UtcNow;
    private TimeSpan _sinceBreak;
    private TimeSpan _sinceWater;
    private bool _batteryWarned;
    private readonly KeepAwakeSession _awake = new();

    public AssistantService(WidgetManager manager)
    {
        _manager = manager;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    /// <summary>Uyku, ekran kapanması ve ekran koruyucuyu geçici olarak engeller.</summary>
    public bool KeepAwake => _awake.Enabled;

    public bool SetKeepAwake(bool enabled)
    {
        try { _awake.SetEnabled(enabled); return true; }
        catch (Exception ex)
        {
            Logger.Error("Uyanık tut değiştirilemedi", ex);
            ToastWindow.Show(L.T("Uyanık tut"), L.T("Uyanık tut değiştirilemedi. Windows ekran koruyucu ve güç ayarlarını kontrol et."));
            return false;
        }
    }

    public void AddReminder(DateTime when, string text) => _manager.ChangeReminder(null, new Reminder(when, text));

    public void RemoveReminder(Reminder reminder) => _manager.ChangeReminder(reminder, null);

    private void Tick()
    {
        var now = DateTime.UtcNow;
        var elapsed = now - _lastTick;
        _lastTick = now;

        // Uygulama kapalıyken zamanı geçenler de açılışta gösterilir.
        foreach (var due in _manager.Settings.Reminders.Where(r => r.When <= DateTime.Now).ToList())
        {
            RemoveReminder(due);
            ToastWindow.Show(L.T("⏰ Hatırlatma"), L.F($"{due.Text}  ({due.When:HH:mm})"), sticky: true);
        }

        CountActiveTime(elapsed);
        CheckBattery();
    }

    /// <summary>Mola ve su süreleri yalnızca bilgisayar başındayken sayılır.</summary>
    private void CountActiveTime(TimeSpan elapsed)
    {
        var idle = IdleTime();
        if (idle > TimeSpan.FromMinutes(5))
        {
            _sinceBreak = TimeSpan.Zero; // Zaten mola verilmiş.
            return;
        }
        if (elapsed > TimeSpan.FromMinutes(1)) return; // Bilgisayar uykudaydı.

        _sinceBreak += elapsed;
        _sinceWater += elapsed;

        if (_manager.Settings.BreakReminder && _sinceBreak >= TimeSpan.FromMinutes(BreakMinutes))
        {
            _sinceBreak = TimeSpan.Zero;
            ToastWindow.Show(L.T("Mola zamanı"), L.F($"{BreakMinutes} dakikadır ekran başındasın. Kalk, biraz uzağa bak."));
        }
        if (_manager.Settings.WaterReminder && _sinceWater >= TimeSpan.FromMinutes(WaterMinutes))
        {
            _sinceWater = TimeSpan.Zero;
            ToastWindow.Show(L.T("Su iç 💧"), L.T("Bir bardak su iyi gelir."));
        }
    }

    private DateTime _nextPeripheral;
    private void CheckBattery()
    {
        if (_manager.Settings.PeripheralAlerts && DateTime.UtcNow>=_nextPeripheral)
        {
            _nextPeripheral=DateTime.UtcNow.AddMinutes(5);
            _=DeskWidgets.Tools.DeviceBattery.WarnLowAsync(_manager.Settings);
        }
        if (!_manager.Settings.BatteryWarning) return;
        var power = Forms.SystemInformation.PowerStatus;
        int percent = (int)Math.Round(power.BatteryLifePercent * 100);
        bool low = power.PowerLineStatus == Forms.PowerLineStatus.Offline && percent <= LowBatteryPercent;

        if (low && !_batteryWarned) ToastWindow.Show(L.T("Pil azalıyor"), L.F($"%{percent} kaldı, şarj aletini tak."), sticky: true);
        _batteryWarned = low;
    }

    private static TimeSpan IdleTime()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        return GetLastInputInfo(ref info)
            ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time))
            : TimeSpan.Zero;
    }

    public void Dispose()
    {
        _timer.Stop();
        try { _awake.Dispose(); }
        catch (Exception ex) { Logger.Error("Uyanık tut kapatılamadı", ex); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint Size;
        public uint Time;
    }

    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
}

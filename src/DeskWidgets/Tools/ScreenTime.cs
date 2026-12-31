using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Bir günün kaydı: program yolu başına etkin saniye ve boşta geçen saniye.</summary>
public sealed class ScreenDay
{
    public Dictionary<string, int> Apps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public int Idle { get; set; }
    public int Active => Apps.Values.Sum();
}

/// <summary>
/// Ekran süresi: etkin pencerenin hangi programa ait olduğunu ve bilgisayarın boşta olup olmadığını sayar.
/// Yalnızca program yolu ve saniye tutulur; pencere başlığı ya da içerik kaydedilmez. Veri %AppData%\DeskWidgets\screentime.json
/// dosyasında kalır, hiçbir yere gönderilmez.
/// </summary>
public sealed class ScreenTime
{
    public const int IdleAfterSeconds = 120;
    public const int KeepDays = 60;

    private readonly string _path;
    private readonly Dictionary<string, ScreenDay> _days = new();
    private readonly object _gate = new();
    private DispatcherTimer? _timer;
    private DateTime _lastTick;
    private DateTime _lastSave = DateTime.Now;
    private bool _dirty;

    /// <summary>Bir programa süre eklendiğinde (arayüz iş parçacığında).</summary>
    public event Action<string>? Counted;

    public ScreenTime(string path)
    {
        _path = path;
        Load();
    }

    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskWidgets", "screentime.json");

    /// <summary>Uygulama boyunca kullanılan örnek.</summary>
    public static ScreenTime Shared { get; } = new(DefaultPath);

    public static string DayKey(DateTime day) => day.ToString("yyyy-MM-dd");

    // ---- Kayıt ----

    /// <summary>Saniyeleri bir güne ekler. <paramref name="exe"/> null ise (ör. kilit ekranı) hiçbir şey sayılmaz.</summary>
    public void Add(DateTime when, string? exe, bool idle, int seconds)
    {
        if (seconds <= 0) return;
        lock (_gate)
        {
            string key = DayKey(when);
            if (!_days.TryGetValue(key, out var day)) _days[key] = day = new ScreenDay();
            if (idle) day.Idle += seconds;
            else if (!string.IsNullOrEmpty(exe)) day.Apps[exe] = day.Apps.GetValueOrDefault(exe) + seconds;
            else return;
            _dirty = true;
        }
    }

    /// <summary>Zamanlayıcıyı başlatır; <paramref name="enabled"/> kapalıysa saniyeler sayılmaz.</summary>
    public void Start(Func<bool> enabled)
    {
        if (_timer is not null) return;
        _lastTick = DateTime.Now;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += (_, _) =>
        {
            var now = DateTime.Now;
            // Uyku/askıdan dönüşte uzun boşlukları saymamak için üst sınır.
            int seconds = (int)Math.Min(5, Math.Round((now - _lastTick).TotalSeconds));
            _lastTick = now;
            if (enabled())
            {
                bool idle = IdleSeconds() >= IdleAfterSeconds;
                var exe = idle ? null : ForegroundExe();
                Add(now, exe, idle, seconds);
                if (exe is not null) Counted?.Invoke(exe);
            }
            if (_dirty && (now - _lastSave).TotalSeconds >= 60) Save();
        };
        _timer.Start();
    }

    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
        Save();
    }

    // ---- Sorgu ----

    public ScreenDay Day(DateTime day)
    {
        lock (_gate)
        {
            if (!_days.TryGetValue(DayKey(day), out var found)) return new ScreenDay();
            return new ScreenDay { Idle = found.Idle, Apps = new Dictionary<string, int>(found.Apps, StringComparer.OrdinalIgnoreCase) };
        }
    }

    /// <summary>Bugünden geriye <paramref name="days"/> günün toplamı: program başına saniye (çoktan aza).</summary>
    public List<KeyValuePair<string, int>> Top(DateTime today, int days)
    {
        var sum = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < days; i++)
            foreach (var (exe, seconds) in Day(today.AddDays(-i)).Apps)
                sum[exe] = sum.GetValueOrDefault(exe) + seconds;
        return sum.OrderByDescending(p => p.Value).ToList();
    }

    public bool HasData
    {
        get { lock (_gate) return _days.Count > 0; }
    }

    public void Clear()
    {
        lock (_gate) { _days.Clear(); _dirty = false; }
        try { if (File.Exists(_path)) File.Delete(_path); } catch (IOException) { }
    }

    // ---- Dosya ----

    public void Save()
    {
        try
        {
            string json;
            lock (_gate)
            {
                Prune();
                json = JsonSerializer.Serialize(_days);
                _dirty = false;
            }
            _lastSave = DateTime.Now;
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string temp = _path + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Error("Ekran süresi kaydedilemedi: " + ex.Message);
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var loaded = JsonSerializer.Deserialize<Dictionary<string, ScreenDay>>(File.ReadAllText(_path));
            if (loaded is null) return;
            foreach (var (key, day) in loaded)
            {
                day.Apps = new Dictionary<string, int>(day.Apps ?? new(), StringComparer.OrdinalIgnoreCase);
                _days[key] = day;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Logger.Error("Ekran süresi okunamadı: " + ex.Message);
        }
    }

    private void Prune()
    {
        string oldest = DayKey(DateTime.Now.AddDays(-KeepDays));
        foreach (var key in _days.Keys.Where(k => string.CompareOrdinal(k, oldest) < 0).ToList()) _days.Remove(key);
    }

    // ---- Biçim ----

    /// <summary>"3s 12d", "45d", "20sn".</summary>
    public static string Format(int seconds)
    {
        if (seconds < 60) return seconds + (L.Language == "en" ? "s" : "sn");
        int minutes = seconds / 60;
        return L.Language == "en"
            ? minutes < 60 ? minutes + "m" : $"{minutes / 60}h {minutes % 60}m"
            : minutes < 60 ? minutes + "d" : $"{minutes / 60}s {minutes % 60}d";
    }

    // ---- Windows ----

    private static string? ForegroundExe()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return null;
        GetWindowThreadProcessId(window, out int pid);
        if (pid == Environment.ProcessId) return null;
        var handle = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            int size = buffer.Capacity;
            if (!QueryFullProcessImageName(handle, 0, buffer, ref size)) return null;
            string exe = buffer.ToString();
            string name = Path.GetFileNameWithoutExtension(exe);
            // Kilit ekranı ve masaüstü kabuğu gerçek bir program kullanımı değildir.
            return name.Equals("LockApp", StringComparison.OrdinalIgnoreCase)
                || name.Equals("LogonUI", StringComparison.OrdinalIgnoreCase)
                || name.Equals("SearchHost", StringComparison.OrdinalIgnoreCase) ? null : exe;
        }
        finally { CloseHandle(handle); }
    }

    private static int IdleSeconds()
    {
        var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return 0;
        return (int)(((uint)Environment.TickCount - info.Time) / 1000);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInputInfo info);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
}

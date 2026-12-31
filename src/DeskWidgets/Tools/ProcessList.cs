using System.Diagnostics;
using DeskWidgets.Core;
using DeskWidgets.Docking;

namespace DeskWidgets.Tools;

/// <summary>Aynı programa ait süreçler tek satırda (ör. tarayıcının onlarca alt süreci).</summary>
/// <param name="Io">Son okumadan beri saniyede okunan + yazılan bayt.</param>
/// <param name="Cpu">Son okumadan beri işlemci yüzdesi (tüm çekirdeklere göre, 0–100).</param>
public sealed record ProcessGroup(string Name, string Exe, int Count, long Memory, double Cpu, bool HasWindow, IReadOnlyList<int> Ids, double Io = 0, int Connections = 0)
{
    public string? Hosts { get; init; }
}

/// <summary>Çalışan programları listeler: pencereli olanlar ve arka planda sessizce çalışanlar.</summary>
public sealed class ProcessList
{
    internal IReadOnlyDictionary<int, ProcessSample> Samples { get; private set; } = new Dictionary<int, ProcessSample>();
    internal long OwnMemory { get; private set; }
    internal bool PrivateMemory { get; private set; }

    internal static string? Hosts(string exe, IEnumerable<int> ids, IReadOnlyDictionary<int, ProcessSample> samples)
    {
        if (!Path.GetFileName(exe).Equals("msedgewebview2.exe", StringComparison.OrdinalIgnoreCase)) return null;
        var owners = ids.GroupBy(id => ProcessSnapshot.WebViewOwner(id, samples) ?? "?", StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.Key, Bytes: g.Sum(id => samples[id].Memory))).OrderByDescending(x => x.Bytes);
        return string.Join(" · ", owners.Select(x => $"{x.Name} {Size(x.Bytes)}"));
    }

    // Arka planda çalışsa da kullanıcının ilgilenmeyeceği altyapı/yardımcı süreçler.
    private static readonly HashSet<string> Infrastructure = new(StringComparer.OrdinalIgnoreCase)
    {
        "conhost", "dllhost", "svchost", "cmd", "powershell", "pwsh", "dotnet", "node", "msedgewebview2", "backgroundTaskHost",
        "RuntimeBroker", "sihost", "taskhostw", "ctfmon", "SearchHost", "ShellHost", "smartscreen", "jucheck", "jusched",
        "VSHelper", "timeout", "MicrosoftStartFeedProvider", "WidgetBoard", "WidgetService", "AppActions", "CrossDeviceResume", "LockApp", "node_repl", "OpenConsole",
        "WindowsTerminal", "vctip", "MSBuild", "VBCSCompiler", "ServiceHub.Host.dotnet.x64",
    };

    private readonly Dictionary<int, (TimeSpan Total, DateTime At, long Io)> _previous = new();
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string WindowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    /// <summary>
    /// DeskWidgets'in yerini tuttuğu ya da çoğu kişi için gereksiz arka plan programları: dosya adı (uzantısız, küçük harf) → neden.
    /// Yalnızca ÖNERİDİR: kullanıcı işaretler, hiçbiri izinsiz kapatılmaz.
    /// </summary>
    private static readonly (string[] Names, string Reason)[] Suggestions =
    {
        (new[] { "flow.launcher", "wox", "keypirinha", "listary", "albert", "powertoys.powerlauncher" }, "Komut kutusu aynı işi yapar"),
        (new[] { "everything" }, "Komut kutusunda dosya arama var (bul …); gelişmiş arama için kalsın"),
        (new[] { "lively" }, "Duvar kâğıdı artık DeskWidgets'te"),
        (new[] { "translucenttb" }, "Görev çubuğu zaten Dock ve üst çubukla değişti"),
        (new[] { "ditto", "clipclip", "clipboardfusion", "1clipboard" }, "Pano geçmişi var"),
        (new[] { "greenshot", "lightshot", "sharex", "snagit32", "snippingtool" }, "Ekran görüntüsü araçları var"),
        (new[] { "rainmeter", "yasb", "xwidget" }, "Widget ve çubuk işini DeskWidgets görür"),
        (new[] { "f.lux", "flux" }, "Koyu mod ve gece ışığı denetim merkezinde"),
        (new[] { "phoneexperiencehost", "crossdeviceservice", "yourphone" }, "Telefon Bağlantısı kullanılmıyorsa gereksiz"),
        (new[] { "jusched", "jucheck", "javaupdate" }, "Java güncelleyicisi; ihtiyaç olunca elle güncellenir"),
        (new[] { "spotifylauncher", "spotifywebhelper" }, "Spotify yardımcısı; müzik widget'ı Spotify'dan bağımsız çalışır"),
        (new[] { "onedrivesetup", "teams", "ms-teams", "skype", "skypeapp" }, "Açılışta kendiliğinden başlayan iletişim uygulaması"),
        (new[] { "adobeipcbroker", "ccxprocess", "creative cloud helper", "adobeupdateservice", "armsvc", "adobearm" }, "Adobe arka plan yardımcıları"),
        (new[] { "miservice", "hpsupportassistant", "hpsysinfo", "omencommandcenterbackground", "omenmqtt", "razerappengine", "razer central", "supportassist", "lenovovantage" }, "Üretici yardımcı yazılımı; çoğu zaman gerekmez"),
    };

    // Dosya adıyla tutulur: güncellenince sürümlü klasörü değişen program yine tanınsın.
    public static bool IsKept(List<string> kept, string exe) => kept.Contains(Path.GetFileName(exe), StringComparer.OrdinalIgnoreCase);

    public static void Keep(List<string> kept, string exe, bool keep)
    {
        kept.RemoveAll(name => name.Equals(Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase));
        if (keep) kept.Add(Path.GetFileName(exe));
    }

    /// <summary>Program önerilen "gereksiz" listesindeyse nedenini verir, değilse null.</summary>
    public static string? SuggestionFor(string exe, List<string>? own = null)
    {
        if (own is not null && IsKept(own, exe)) return "Senin kuralın: her zaman önerilir";
        var file = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
        foreach (var (names, reason) in Suggestions)
            if (names.Contains(file)) return reason;
        return null;
    }

    public static bool IsInfrastructure(string exe)
    {
        var file = Path.GetFileNameWithoutExtension(exe);
        return Infrastructure.Contains(file) || file.Contains("crashreporter", StringComparison.OrdinalIgnoreCase) ||
               file.Contains("updater", StringComparison.OrdinalIgnoreCase) || exe.Contains("\\SystemApps\\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Tüm kullanıcı programlarını okur. Windows klasöründekiler ve bu uygulamanın kendisi listede yoktur.</summary>
    public List<ProcessGroup> Read(DateTime? clock = null)
    {
        var now = clock ?? DateTime.Now;
        using var current = Process.GetCurrentProcess();
        int session = current.SessionId;
        var snapshot = ProcessSnapshot.Read();
        var samples = snapshot.Items.ToDictionary(p => p.Id);
        long own = 0;
        var windowed = new HashSet<string>(RunningApps.Read().Select(a => a.ExePath).Where(p => p.Length > 0), StringComparer.OrdinalIgnoreCase);
        var connections = ProcessIo.Connections();
        var groups = new Dictionary<string, (List<int> Ids, long Memory, double Cpu, double Io, int Connections)>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<int>();

        foreach (var process in snapshot.Items)
        {
            if (process.Session != session) continue;
            var exe = RunningApps.ExePath(process.Id);
            if (string.IsNullOrEmpty(exe)) continue;
            if (exe.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) ||
                process.Name.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase) &&
                ProcessSnapshot.WebViewOwner(process.Id, samples) == "DeskWidgets")
            {
                own += process.Memory;
                continue;
            }
            if (exe.StartsWith(WindowsDir, StringComparison.OrdinalIgnoreCase)) continue;
            double cpu = 0, io = 0;
            var bytes = ProcessIo.Bytes(process.Id);
            var total = process.Cpu;
            seen.Add(process.Id);
            if (_previous.TryGetValue(process.Id, out var before) && now > before.At)
            {
                io = Math.Max(0, bytes - before.Io) / (now - before.At).TotalSeconds;
                cpu = 100 * (total - before.Total).TotalSeconds / (now - before.At).TotalSeconds / Environment.ProcessorCount;
            }
            _previous[process.Id] = (total, now, bytes);

            if (!groups.TryGetValue(exe, out var g)) g = (new List<int>(), 0, 0, 0, 0);
            g.Ids.Add(process.Id);
            groups[exe] = (g.Ids, g.Memory + process.Memory, g.Cpu + Math.Max(0, cpu), g.Io + io, g.Connections + connections.GetValueOrDefault(process.Id));
        }
        Samples = samples;
        OwnMemory = own;
        PrivateMemory = snapshot.Private;
        foreach (var gone in _previous.Keys.Where(id => !seen.Contains(id)).ToList()) _previous.Remove(gone);

        return groups.Select(g => new ProcessGroup(Name(g.Key), g.Key, g.Value.Ids.Count, g.Value.Memory, Math.Min(100, g.Value.Cpu), windowed.Contains(g.Key), g.Value.Ids, g.Value.Io, g.Value.Connections) { Hosts = Hosts(g.Key, g.Value.Ids, samples) })
            .OrderByDescending(g => g.Memory).ToList();
    }

    /// <summary>Satır altına eklenen "okuma/yazma … · N bağlantı"; kayda değer bir şey yoksa boş.</summary>
    public static string Activity(ProcessGroup group) =>
        (group.Io >= 100 * 1024 ? $" · okuma/yazma {(group.Io < 1 << 20 ? $"{group.Io / 1024:0} KB" : Size((long)group.Io))}/sn" : "") + (group.Connections > 0 ? $" · {group.Connections} bağlantı" : "");

    private static string Name(string exe)
    {
        if (Names.TryGetValue(exe, out var cached)) return cached;
        var name = Path.GetFileNameWithoutExtension(exe);
        try
        {
            var description = FileVersionInfo.GetVersionInfo(exe).FileDescription;
            if (!string.IsNullOrWhiteSpace(description) && !description.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = description.Trim();
        }
        catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException) { }
        return Names[exe] = Core.AppNames.Clean(name);
    }

    /// <summary>Pencereli programa kapatma isteği yollar (kayıt sorabilir); penceresizi sonlandırır. Kaç süreç etkilendi döner.</summary>
    public static int Close(ProcessGroup group)
    {
        int affected = 0;
        foreach (var id in group.Ids)
        {
            try
            {
                using var process = Process.GetProcessById(id);
                if (group.HasWindow) { if (process.CloseMainWindow()) affected++; }
                else { process.Kill(); affected++; }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        return affected;
    }

    public static string Size(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes / (double)(1L << 20):0} MB";
}

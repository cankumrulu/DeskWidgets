using System.Diagnostics;
using System.Xml.Linq;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Bir optimizasyonun sonucu; Freed ölçülen boşalan bellek (bayt).</summary>
public sealed record OptimizeRecord(DateTime At, int Programs, long Freed);

/// <summary>"Son optimizasyonu geri al": kapatılan programları yeniden başlatır, kapatılan açılış kayıtlarını geri açar.</summary>
public static class OptimizeUndo
{
    /// <summary>Kapatmadan önceki ve sonraki kullanımın farkı. Başka programların oynamasıyla eksiye
    /// düşmez, kapatılanların toplamını da aşamaz.</summary>
    public static long Measured(long usedBefore, long usedAfter, long closedTotal) => Math.Clamp(usedBefore - usedAfter, 0, closedTotal);

    public static void Record(List<OptimizeRecord> history, OptimizeRecord record)
    {
        history.RemoveAll(r => r.At < record.At.AddDays(-7));
        history.Add(record);
    }

    public static (int Times, int Programs, long Freed) Week(IEnumerable<OptimizeRecord> history, DateTime now)
    {
        var recent = history.Where(r => r.At >= now.AddDays(-7)).ToList();
        return (recent.Count, recent.Sum(r => r.Programs), recent.Sum(r => r.Freed));
    }

    public static string Key(StartupEntry entry) => $"{entry.Kind}|{entry.Name}";

    /// <summary>Komut satırında programdan sonra gelen bağımsız değişkenler ("--tray" gibi).</summary>
    public static string Arguments(string command)
    {
        command = Environment.ExpandEnvironmentVariables(command.Trim());
        int end = command.StartsWith('"')
            ? command.IndexOf('"', 1) + 1
            : command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) is var at and >= 0 ? at + 4 : 0;
        return end > 0 ? command[end..].Trim() : "";
    }

    /// <summary>Geri getirilenler kayıttan silinir; başlatılamayanlar kalır. Kaç program başlatılamadığını döner.</summary>
    public static int Restore(List<string> closed, List<string> startup)
    {
        var entries = StartupApps.Read();
        foreach (var entry in entries.Where(e => startup.Contains(Key(e))).ToList())
            if (entry.Enabled || StartupApps.SetEnabled(entry, true)) startup.Remove(Key(entry));

        int failed = 0;
        foreach (var exe in closed.ToList())
        {
            try
            {
                if (!IsRunning(exe)) Launch(exe, entries.FirstOrDefault(e => e.Runs(exe)));
                closed.Remove(exe);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException or InvalidOperationException)
            {
                Logger.Error($"Yeniden başlatılamadı: {exe}", ex);
                failed++;
            }
        }
        return failed;
    }

    private static bool IsRunning(string exe)
    {
        var running = false;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
            using (process)
            {
                try { running |= exe.Equals(process.MainModule?.FileName, StringComparison.OrdinalIgnoreCase); }
                catch (System.ComponentModel.Win32Exception) { }
            }
        return running;
    }

    private static void Launch(string exe, StartupEntry? entry)
    {
        // Mağaza uygulamasının exe'si doğrudan çalıştırılamaz; Windows'un uygulama listesinden açılır.
        if (StoreId(exe) is { } id)
        {
            Process.Start("explorer.exe", $"shell:AppsFolder\\{id}")?.Dispose();
            return;
        }
        if (!File.Exists(exe)) throw new FileNotFoundException("Program artık yok", exe);
        // Açılışta nasıl başlıyorsa öyle: kısayoluyla ya da aynı bağımsız değişkenlerle (çoğu "gizli başla" der).
        var start = entry?.Kind == StartupKind.Folder
            ? new ProcessStartInfo(entry.Command)
            : new ProcessStartInfo(exe, entry is { Kind: StartupKind.RunUser or StartupKind.RunMachine or StartupKind.RunMachine32 } ? Arguments(entry.Command) : "");
        start.UseShellExecute = true;
        start.WorkingDirectory = Path.GetDirectoryName(exe)!;
        Process.Start(start)?.Dispose();
    }

    /// <summary>"…\WindowsApps\Ad_1.0_x64__yayıncı\app\x.exe" → "Ad_yayıncı!UygulamaKimliği"; mağaza uygulaması değilse null.</summary>
    public static string? StoreId(string exe)
    {
        const string marker = @"\WindowsApps\";
        int start = exe.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        start += marker.Length;
        int end = exe.IndexOf('\\', start);
        if (end < 0) return null;
        var parts = exe[start..end].Split('_');
        if (parts.Length < 2) return null;
        try
        {
            var apps = XDocument.Load(Path.Combine(exe[..end], "AppxManifest.xml")).Descendants().Where(e => e.Name.LocalName == "Application").ToList();
            var inside = exe[(end + 1)..];
            var app = apps.FirstOrDefault(a => inside.Equals((string?)a.Attribute("Executable"), StringComparison.OrdinalIgnoreCase)) ?? apps.FirstOrDefault();
            return app is null ? null : $"{parts[0]}_{parts[^1]}!{(string?)app.Attribute("Id")}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return null;
        }
    }
}

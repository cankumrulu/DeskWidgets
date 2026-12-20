using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <param name="Command">Komut satırı; kısayolda dosya yolu, mağaza uygulamasında "aile\görev", zamanlanmış görevde görev yolu.</param>
/// <param name="NeedsAdmin">Değiştirirken Windows yönetici izni sorar.</param>
/// <param name="Icon">İkonun okunacağı yer; boşsa <paramref name="Exe"/>.</param>
/// <param name="Folder">Mağaza uygulamasının kurulu olduğu klasör.</param>
public sealed record StartupEntry(string Name, string Command, string Exe, string Source, bool Enabled, bool CanToggle, StartupKind Kind,
    bool NeedsAdmin = false, string? Icon = null, string? Folder = null)
{
    /// <summary>Bu kayıt, çalışan şu programı mı başlatıyor?</summary>
    public bool Runs(string exe) => Folder is null
        ? Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)
        : exe.StartsWith(Folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}

public enum StartupKind { RunUser, RunMachine, RunMachine32, Folder, Store, Task }

/// <summary>
/// Windows'un açılışta başlattığı programları (kayıt defteri, Başlangıç klasörü, mağaza uygulamaları, zamanlanmış görevler)
/// listeler ve Görev Yöneticisi'nin kullandığı yöntemlerle açıp kapatır. Hiçbir kayıt ya da dosya silinmez.
/// </summary>
public static class StartupApps
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunPath32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ApprovedRun32 = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
    private const string ApprovedFolder = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
    private const string StoreData = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";
    private static readonly ConcurrentDictionary<string, (string Name, string Folder)?> Packages = new(StringComparer.OrdinalIgnoreCase);

    public static List<StartupEntry> Read()
    {
        var entries = new List<StartupEntry>();
        ReadRun(Registry.CurrentUser, RunPath, ApprovedRun, "Kayıt defteri (kullanıcı)", StartupKind.RunUser, entries);
        ReadRun(Registry.LocalMachine, RunPath, ApprovedRun, "Kayıt defteri (tüm kullanıcılar)", StartupKind.RunMachine, entries);
        ReadRun(Registry.LocalMachine, RunPath32, ApprovedRun32, "Kayıt defteri (tüm kullanıcılar)", StartupKind.RunMachine32, entries);
        ReadStore(entries);
        ReadTasks(entries);

        var folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        if (Directory.Exists(folder))
        {
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedFolder);
            foreach (var file in Directory.EnumerateFiles(folder).Where(f => !Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)))
            {
                var name = Path.GetFileName(file);
                entries.Add(new StartupEntry(Path.GetFileNameWithoutExtension(file), file, ShortcutTarget(file), "Başlangıç klasörü", IsEnabled(approved, name), true, StartupKind.Folder));
            }
        }
        return entries.OrderBy(e => !e.Enabled).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void ReadRun(RegistryKey hive, string runPath, string approvedPath, string source, StartupKind kind, List<StartupEntry> into)
    {
        try
        {
            using var run = hive.OpenSubKey(runPath);
            if (run is null) return;
            using var approved = hive.OpenSubKey(approvedPath);
            foreach (var name in run.GetValueNames())
            {
                var command = run.GetValue(name) as string ?? "";
                if (command.Length == 0) continue;
                var admin = kind != StartupKind.RunUser;
                into.Add(new StartupEntry(name, command, ExtractExe(command), source, IsEnabled(approved, name), !admin || Quotable(name), kind, admin));
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Logger.Error("Başlangıç kayıtları okunamadı", ex);
        }
    }

    /// <summary>StartupApproved verisi: ilk bayt çift (02, 06) ise açık, tek (03) ise kapalı. Kayıt yoksa açık sayılır.</summary>
    private static bool IsEnabled(RegistryKey? approved, string name) =>
        approved?.GetValue(name) is not byte[] { Length: > 0 } data || (data[0] & 1) == 0;

    /// <summary>Yönetici izni gerekiyorsa Windows'un izin penceresi açılır ve yanıtlanana dek bekler; arka planda çağır.</summary>
    public static bool SetEnabled(StartupEntry entry, bool enabled)
    {
        if (!entry.CanToggle) return false;
        try
        {
            switch (entry.Kind)
            {
                case StartupKind.Store:
                    var parts = entry.Command.Split('\\', 2);
                    using (var task = Registry.CurrentUser.OpenSubKey($@"{StoreData}\{parts[0]}\{parts[1]}", writable: true))
                    {
                        if (task is null) return false;
                        task.SetValue("State", enabled ? 2 : 1, RegistryValueKind.DWord);
                        if (enabled) task.SetValue("UserEnabledStartupOnce", 1, RegistryValueKind.DWord);
                    }
                    return true;
                case StartupKind.Task:
                    return SetTaskEnabled(entry.Command, enabled);
                case StartupKind.RunMachine or StartupKind.RunMachine32:
                    var path = entry.Kind == StartupKind.RunMachine ? ApprovedRun : ApprovedRun32;
                    return Elevated("reg.exe", $"add \"HKLM\\{path}\" /v \"{entry.Name}\" /t REG_BINARY /d {Convert.ToHexString(Approval(enabled))} /f");
                default:
                    using (var key = Registry.CurrentUser.CreateSubKey(entry.Kind == StartupKind.Folder ? ApprovedFolder : ApprovedRun, writable: true))
                        key.SetValue(entry.Kind == StartupKind.Folder ? Path.GetFileName(entry.Command) : entry.Name, Approval(enabled), RegistryValueKind.Binary);
                    return true;
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or COMException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Başlangıç ayarı değiştirilemedi", ex);
            return false;
        }
    }

    private static byte[] Approval(bool enabled)
    {
        var data = new byte[12];
        data[0] = enabled ? (byte)2 : (byte)3;
        if (!enabled) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
        return data;
    }

    /// <summary>Ad, tırnak içinde bir komut satırı bağımsız değişkeni olarak güvenle verilebilir mi?</summary>
    public static bool Quotable(string name) => name.Length > 0 && !name.Contains('"') && !name.EndsWith('\\');

    /// <summary>Windows'un kendi aracını yönetici izniyle çalıştırır; izin verilmezse Win32Exception fırlar.</summary>
    private static bool Elevated(string tool, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, tool), arguments)
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
        });
        if (process is null) return false;
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    private static void ReadStore(List<StartupEntry> into)
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(StoreData);
            if (root is null) return;
            foreach (var family in root.GetSubKeyNames())
            {
                using var app = root.OpenSubKey(family);
                if (app is null) continue;
                foreach (var taskId in app.GetSubKeyNames())
                {
                    using var task = app.OpenSubKey(taskId);
                    if (task?.GetValue("State") is not int state || Package(family) is not { } package) continue;
                    if (StartupTaskOf(Path.Combine(package.Folder, "AppxManifest.xml"), taskId) is not var (appId, executable)) continue;
                    // 0 kapalı, 1 kullanıcı kapatmış, 2 açık, 3/4 kuruluş ilkesiyle kapalı/açık (değiştirilemez).
                    into.Add(new StartupEntry(package.Name, $"{family}\\{taskId}", executable.Length > 0 ? Path.Combine(package.Folder, executable) : "",
                        "Mağaza uygulaması", state is 2 or 4, state <= 2, StartupKind.Store,
                        Icon: $"shell:AppsFolder\\{family}!{appId}", Folder: package.Folder));
                }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Logger.Error("Mağaza uygulamalarının başlangıç görevleri okunamadı", ex);
        }
    }

    private static (string Name, string Folder)? Package(string family) => Packages.GetOrAdd(family, key =>
    {
        try
        {
            var package = new Windows.Management.Deployment.PackageManager().FindPackagesForUser("", key).FirstOrDefault();
            return package is null ? null : (package.DisplayName, package.InstalledLocation.Path);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or IOException or ArgumentException)
        {
            return null;
        }
    });

    /// <summary>Paket bildiriminde bu kimlikte bir başlangıç görevi varsa, onu taşıyan uygulama ve çalıştırdığı dosya.</summary>
    private static (string AppId, string Executable)? StartupTaskOf(string manifest, string taskId)
    {
        try
        {
            var task = XDocument.Load(manifest).Descendants().FirstOrDefault(e => e.Name.LocalName == "StartupTask" && (string?)e.Attribute("TaskId") == taskId);
            var app = task?.Ancestors().FirstOrDefault(e => e.Name.LocalName == "Application");
            if (app is null) return null;
            var executable = (string?)task!.Parent?.Attribute("Executable") ?? (string?)app.Attribute("Executable") ?? "";
            return ((string?)app.Attribute("Id") ?? "", executable);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return null;
        }
    }

    private static dynamic TaskService()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        service.Connect();
        return service;
    }

    private static void ReadTasks(List<StartupEntry> into)
    {
        try
        {
            ReadTasks(TaskService().GetFolder("\\"), into);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or IOException)
        {
            Logger.Error("Zamanlanmış görevler okunamadı", ex);
        }
    }

    /// <summary>Oturum açınca ya da bilgisayar açılınca çalışan, Windows'a ait olmayan görevler.</summary>
    private static void ReadTasks(dynamic folder, List<StartupEntry> into)
    {
        foreach (dynamic task in folder.GetTasks(0)) // gizli görevler alınmaz
        {
            try
            {
                dynamic definition = task.Definition;
                var atStart = false;
                foreach (dynamic trigger in definition.Triggers) atStart |= (int)trigger.Type is 8 or 9;
                if (!atStart) continue;
                var command = "";
                foreach (dynamic action in definition.Actions)
                    if ((int)action.Type == 0) { command = Environment.ExpandEnvironmentVariables(((string)action.Path).Trim('"')); break; }
                string name = task.Name, path = task.Path;
                // RunLevel 1: yönetici yetkisiyle çalışan görev; onu yalnızca yönetici değiştirebilir.
                var admin = (int)definition.Principal.RunLevel == 1;
                into.Add(new StartupEntry(Regex.Replace(name, @"-sid-S-[\d-]+$", ""), path, command, "Zamanlanmış görev",
                    (bool)task.Enabled, Quotable(path), StartupKind.Task, admin));
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or IOException)
            {
                // Okunmasına izin verilmeyen görev listelenmez.
            }
        }
        foreach (dynamic child in folder.GetFolders(0))
            if (!((string)child.Path).StartsWith(@"\Microsoft", StringComparison.OrdinalIgnoreCase)) ReadTasks(child, into);
    }

    private static bool SetTaskEnabled(string path, bool enabled)
    {
        try
        {
            TaskService().GetFolder("\\").GetTask(path).Enabled = enabled;
            return true;
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            return Elevated("schtasks.exe", $"/Change /TN \"{path}\" /{(enabled ? "ENABLE" : "DISABLE")}");
        }
    }

    /// <summary>"\"C:\\Program Files\\X\\x.exe\" --arg" ya da "C:\\X\\x.exe /s" → x.exe yolu.</summary>
    public static string ExtractExe(string command)
    {
        command = Environment.ExpandEnvironmentVariables(command.Trim());
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            return end > 1 ? command[1..end] : command.Trim('"');
        }
        int exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe >= 0 ? command[..(exe + 4)] : command;
    }

    private static string ShortcutTarget(string path)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return path;
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            return (string)shell.CreateShortcut(path).TargetPath;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return path;
        }
    }
}

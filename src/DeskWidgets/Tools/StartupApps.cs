using Microsoft.Win32;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <param name="Source">Kullanıcıya gösterilen kaynak: "Kayıt defteri (kullanıcı)", "Başlangıç klasörü", "Kayıt defteri (tüm kullanıcılar)".</param>
/// <param name="CanToggle">Tüm kullanıcılar için olanlar yönetici izni ister; yalnızca listelenir.</param>
public sealed record StartupEntry(string Name, string Command, string Exe, string Source, bool Enabled, bool CanToggle, StartupKind Kind);

public enum StartupKind { RunUser, RunMachine, Folder }

/// <summary>
/// Windows'un açılışta başlattığı programları listeler ve Görev Yöneticisi'nin kullandığı yöntemle (StartupApproved) açıp kapatır.
/// Hiçbir kayıt ya da dosya silinmez; kapatma tek tıkla geri alınır.
/// </summary>
public static class StartupApps
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ApprovedFolder = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

    public static List<StartupEntry> Read()
    {
        var entries = new List<StartupEntry>();
        ReadRun(Registry.CurrentUser, ApprovedRun, "Kayıt defteri (kullanıcı)", StartupKind.RunUser, true, entries);
        ReadRun(Registry.LocalMachine, ApprovedRun, "Kayıt defteri (tüm kullanıcılar)", StartupKind.RunMachine, false, entries);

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

    private static void ReadRun(RegistryKey hive, string approvedPath, string source, StartupKind kind, bool canToggle, List<StartupEntry> into)
    {
        try
        {
            using var run = hive.OpenSubKey(RunPath);
            if (run is null) return;
            using var approved = hive.OpenSubKey(approvedPath);
            foreach (var name in run.GetValueNames())
            {
                var command = run.GetValue(name) as string ?? "";
                if (command.Length == 0) continue;
                into.Add(new StartupEntry(name, command, ExtractExe(command), source, IsEnabled(approved, name), canToggle, kind));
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

    public static bool SetEnabled(StartupEntry entry, bool enabled)
    {
        if (!entry.CanToggle) return false;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(entry.Kind == StartupKind.Folder ? ApprovedFolder : ApprovedRun, writable: true);
            var name = entry.Kind == StartupKind.Folder ? Path.GetFileName(entry.Command) : entry.Name;
            var data = new byte[12];
            data[0] = enabled ? (byte)2 : (byte)3;
            if (!enabled) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
            key.SetValue(name, data, RegistryValueKind.Binary);
            return true;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Logger.Error("Başlangıç ayarı değiştirilemedi", ex);
            return false;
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
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            return path;
        }
    }
}

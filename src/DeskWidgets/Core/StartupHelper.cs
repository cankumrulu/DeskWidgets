using Microsoft.Win32;

namespace DeskWidgets.Core;

/// <summary>HKCU\...\Run anahtarı ile "Windows ile başlat" desteği (yönetici izni gerekmez).</summary>
public static class StartupHelper
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DeskWidgets";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
    }

    /// <summary>Açılışta çalışacak kopya şu an çalışan değilse onun yolu; yoksa null.</summary>
    public static string? OtherCopy()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return Environment.ProcessPath is { } current ? OtherCopy(key?.GetValue(ValueName) as string, current, File.Exists) : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    internal static string? OtherCopy(string? command, string current, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        // Kayıt "C:\yol\DeskWidgets.exe" biçiminde, tırnaksız ya da parametreli olabilir.
        var text = command.Trim();
        int end = text.StartsWith('"') ? text.IndexOf('"', 1) : text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) + 4;
        if (end < 4) return null;
        var path = text.StartsWith('"') ? text[1..end] : text[..end];
        return Path.GetFileName(path).Equals("DeskWidgets.exe", StringComparison.OrdinalIgnoreCase)
            && !path.Equals(current, StringComparison.OrdinalIgnoreCase) && exists(path) ? path : null;
    }

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled && Environment.ProcessPath is { } exe)
                key.SetValue(ValueName, $"\"{exe}\"");
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            Logger.Error("Başlangıç ayarı değiştirilemedi", ex);
        }
    }
}

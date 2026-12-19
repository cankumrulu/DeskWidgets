namespace DeskWidgets.Core;

/// <summary>Basit dosya günlüğü: %AppData%\DeskWidgets\log.txt (1 MB'ı geçince sıfırlanır).</summary>
public static class Logger
{
    private static readonly object Gate = new();
    private const long MaxBytes = 1024 * 1024;

    public static void Error(string message, Exception? ex = null)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsStore.Folder);
                var path = Path.Combine(SettingsStore.Folder, "log.txt");
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes) File.Delete(path);
                var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{(ex is null ? "" : ": " + ex)}{Environment.NewLine}";
                File.AppendAllText(path, line);
            }
        }
        catch
        {
            // Günlük yazılamazsa uygulamayı düşürmeyelim.
        }
    }
}

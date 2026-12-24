using System.ComponentModel;
using System.Diagnostics;

namespace DeskWidgets.Tools;

/// <summary>Oturum yenilemeyi Claude Code'un model isteği göndermeyen kendi tanılamasına bırakır.</summary>
internal static class ClaudeTokenRefresh
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTime _nextAttempt;

    public static async Task RefreshAsync()
    {
        await Gate.WaitAsync();
        try
        {
            if (DateTime.UtcNow < _nextAttempt) return;
            _nextAttempt = DateTime.UtcNow.AddMinutes(5);
            var executable = FindExecutable();
            if (executable is null) return;
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo(executable)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    ArgumentList = { "doctor" }
                }
            };
            var config = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            if (!string.IsNullOrWhiteSpace(config))
                process.StartInfo.Environment["CLAUDE_CONFIG_DIR"] = Path.GetFullPath(config);
            bool started = false;
            try
            {
                started = process.Start();
                if (!started) return;
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or OperationCanceledException or InvalidOperationException)
            {
                // Sağlayıcının giriş akışı gereken durumlarda kullanım kartı açıklama gösterir.
            }
            finally
            {
                if (started)
                {
                    try { if (!process.HasExited) process.Kill(); }
                    catch (InvalidOperationException) { }
                    catch (Win32Exception) { }
                }
            }
        }
        finally { Gate.Release(); }
    }

    private static string? FindExecutable()
    {
        string local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin", "claude.exe");
        if (File.Exists(local)) return local;
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var directory = folder.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(directory)) continue;
            var candidate = Path.Combine(directory, "claude.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}

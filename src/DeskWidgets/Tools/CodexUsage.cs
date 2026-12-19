using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace DeskWidgets.Tools;

internal static class CodexUsage
{
    private const string Initialize = """{"id":1,"method":"initialize","params":{"clientInfo":{"name":"desk_widgets","version":"1.0"}}}""";
    private const string Initialized = """{"method":"initialized"}""";
    private const string ReadLimits = """{"id":2,"method":"account/rateLimits/read"}""";

    public static async Task<RateLimitSnapshot?> FetchAsync()
    {
        var executable = FindExecutable();
        if (executable is null) return null;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var cancellation = timeout.Token;
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                ArgumentList = { "app-server", "--listen", "stdio://" }
            }
        };

        bool started = false;
        try
        {
            started = process.Start();
            if (!started) return null;
            process.BeginErrorReadLine();
            await SendAsync(process, Initialize, cancellation);
            using var handshake = await ReadResponseAsync(process, 1, cancellation);
            if (handshake is null || !handshake.RootElement.TryGetProperty("result", out _)) return null;

            await SendAsync(process, Initialized, cancellation);
            await SendAsync(process, ReadLimits, cancellation);
            using var response = await ReadResponseAsync(process, 2, cancellation);
            if (response is null || !response.RootElement.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object ||
                !result.TryGetProperty("rateLimits", out var limits) || limits.ValueKind != JsonValueKind.Object)
                return null;

            var now = DateTime.Now;
            return new RateLimitSnapshot(
                ReadWindow(limits, 300, now), ReadWindow(limits, 10080, now), now);
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or OperationCanceledException or JsonException or InvalidOperationException)
        {
            return null;
        }
        finally
        {
            if (started)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
        }
    }

    private static async Task SendAsync(Process process, string request, CancellationToken cancellation)
    {
        await process.StandardInput.WriteLineAsync(request.AsMemory(), cancellation);
        await process.StandardInput.FlushAsync(cancellation);
    }

    private static async Task<JsonDocument?> ReadResponseAsync(Process process, int id, CancellationToken cancellation)
    {
        while (await process.StandardOutput.ReadLineAsync(cancellation) is { } line)
        {
            var message = JsonDocument.Parse(line);
            if (message.RootElement.ValueKind == JsonValueKind.Object &&
                message.RootElement.TryGetProperty("id", out var responseId) &&
                responseId.ValueKind == JsonValueKind.Number && responseId.TryGetInt32(out int value) && value == id)
                return message;

            message.Dispose();
        }

        return null;
    }

    private static LimitWindow? ReadWindow(JsonElement limits, int minutes, DateTime now)
    {
        foreach (var name in new[] { "primary", "secondary" })
        {
            if (!limits.TryGetProperty(name, out var window) || window.ValueKind != JsonValueKind.Object ||
                !window.TryGetProperty("windowDurationMins", out var duration) || duration.ValueKind != JsonValueKind.Number ||
                !duration.TryGetInt32(out int length) || length != minutes ||
                !window.TryGetProperty("usedPercent", out var used) || used.ValueKind != JsonValueKind.Number ||
                !window.TryGetProperty("resetsAt", out var at) || at.ValueKind != JsonValueKind.Number ||
                !at.TryGetInt64(out var seconds) || seconds is < 0 or > 253402300799)
                continue;

            var resets = DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime;
            if (resets > now) return new LimitWindow(used.GetDouble(), resets);
        }

        return null;
    }

    private static string? FindExecutable()
    {
        var architecture = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        var target = architecture == "arm64" ? "aarch64" : "x86_64";
        var npm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm");
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        foreach (var directory in directories.Prepend(npm))
        {
            var path = directory.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(path)) continue;
            var executable = Path.Combine(path, "codex.exe");
            if (File.Exists(executable)) return executable;

            var package = Path.Combine(path, "node_modules", "@openai", "codex");
            executable = Path.Combine(package, "node_modules", "@openai", $"codex-win32-{architecture}",
                "vendor", $"{target}-pc-windows-msvc", "bin", "codex.exe");
            if (File.Exists(executable)) return executable;
        }

        return null;
    }
}

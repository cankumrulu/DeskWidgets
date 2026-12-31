using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Oynatıcının çözemediği videonun (H.265, eski MPEG-4…) her bilgisayarda oynayan H.264 kopyasını yapar.
/// Kaynak değişmez, hiçbir dosyanın üzerine yazılmaz.
/// </summary>
public static class VideoConverter
{
    private static CancellationTokenSource? _cancel;

    /// <summary>Dönüştürülen dosya; iş yoksa null. Pencere kapatılıp açılsa da iş sürer.</summary>
    public static string? Source { get; private set; }

    public static string Status { get; private set; } = "";

    public static event Action? Changed;

    /// <summary>Gerekirse araçları indirir, sonra dönüştürür. Arayüz iş parçacığından çağrılır; olmazsa null.</summary>
    public static async Task<string?> RunAsync(string video)
    {
        if (Source is not null) return null;
        Source = video;
        using var cancel = _cancel = new CancellationTokenSource();
        try
        {
            if (!File.Exists(GifConverter.FfmpegPath))
                await Downloader.InstallAsync(new Progress<(string Text, double Percent)>(p => Report($"{p.Text}  %{p.Percent:0}")), cancel.Token);
            Report("Dönüştürülüyor…");
            var progress = new Progress<double>(percent => Report($"Dönüştürülüyor…  %{percent:0}"));
            return await ToH264Async(video, GifConverter.FfmpegPath, progress, cancel.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Logger.Error("Video dönüştürülemedi: " + video, ex);
            return null;
        }
        finally
        {
            Source = null;
            _cancel = null;
            Report("");
        }
    }

    public static void Cancel() => _cancel?.Cancel();

    private static void Report(string status)
    {
        // Geç gelen ilerleme bildirimi biten işin ardından yazıyı geri getirmesin.
        if (Source is null) status = "";
        Status = status;
        Changed?.Invoke();
    }

    /// <summary>Yeni dosyanın yolu; ffmpeg başaramazsa null.</summary>
    public static async Task<string?> ToH264Async(string video, string ffmpeg, IProgress<double>? progress = null,
        CancellationToken cancel = default)
    {
        if (!File.Exists(ffmpeg) || !File.Exists(video)) return null;
        var folder = Path.GetDirectoryName(Path.GetFullPath(video))!;
        // Yarım kalan çıktı görünmesin: önce geçici ada yazılır.
        var temp = Path.Combine(folder, $".dw-{Guid.NewGuid():N}.mp4");
        var info = new ProcessStartInfo(ffmpeg)
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "-hide_banner", "-nostats", "-progress", "pipe:1", "-n", "-i", video,
                     "-map", "0:v:0", "-map", "0:a:0?",
                     // Kenarlar çift sayı olmalı; 4K'dan büyüğü küçültülür.
                     "-vf", "pad=ceil(iw/2)*2:ceil(ih/2)*2", "-c:v", "libx264", "-preset", "veryfast", "-crf", "14",
                     "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "256k", "-movflags", "+faststart", temp })
            info.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(info)!;
            double total = 0;
            var lastError = "";
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                lastError = e.Data;
                if (total == 0 && Regex.Match(e.Data, @"Duration: (\d+:\d+:\d+\.\d+)") is { Success: true } m)
                    total = TimeSpan.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture).TotalSeconds;
            };
            process.BeginErrorReadLine();
            try
            {
                while (await process.StandardOutput.ReadLineAsync(cancel) is { } line)
                    if (total > 0 && line.StartsWith("out_time_us=") && long.TryParse(line.AsSpan(12), out var microseconds))
                        progress?.Report(Math.Clamp(microseconds / 1e4 / total, 0, 100));
                await process.WaitForExitAsync(cancel);
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                await process.WaitForExitAsync();
                throw;
            }
            if (process.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0)
            {
                Logger.Error($"ffmpeg videoyu dönüştüremedi: {lastError}");
                return null;
            }
            var path = FileConverter.UniquePath(Path.Combine(folder, Path.GetFileNameWithoutExtension(video) + " (H264).mp4"));
            File.Move(temp, path);
            return path;
        }
        finally
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}

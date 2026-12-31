using System.Diagnostics;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Videodan kısa bir GIF (İndirici'nin kurduğu ffmpeg ile). Kaynak değişmez, hiçbir dosyanın üzerine yazılmaz.</summary>
public static class GifConverter
{
    public const int Seconds = 15;
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".mp4", ".webm", ".mkv", ".mov", ".avi", ".wmv", ".m4v" };

    public static string FfmpegPath => Path.Combine(Downloader.ToolsFolder, "ffmpeg.exe");

    public static bool IsVideo(string path) => File.Exists(path) && Extensions.Contains(Path.GetExtension(path));

    /// <summary>İlk <see cref="Seconds"/> saniye, en çok 480 px genişlik, 12 kare/sn. Yeni dosyanın yolu; olmazsa null.</summary>
    public static async Task<string?> ToGifAsync(string video, string? ffmpeg = null)
    {
        ffmpeg ??= FfmpegPath;
        if (!File.Exists(ffmpeg) || !File.Exists(video)) return null;
        var folder = Path.GetDirectoryName(video) ?? "";
        // Yarım kalan çıktı görünmesin: önce geçici ada yazılır.
        var temp = Path.Combine(folder, $".dw-{Guid.NewGuid():N}.gif");
        var info = new ProcessStartInfo(ffmpeg) { CreateNoWindow = true, UseShellExecute = false };
        foreach (var argument in new[] { "-v", "error", "-n", "-t", Seconds.ToString(), "-i", video,
                     "-filter_complex", "fps=12,scale='min(480,iw)':-1:flags=lanczos,split[a][b];[a]palettegen[p];[b][p]paletteuse", temp })
            info.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(info)!;
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            try { await process.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException) { process.Kill(); await process.WaitForExitAsync(); }
            if (process.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0) return null;
            var path = FileConverter.UniquePath(Path.Combine(folder, Path.GetFileNameWithoutExtension(video) + ".gif"));
            File.Move(temp, path);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("GIF yapılamadı: " + video, ex);
            return null;
        }
        finally
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Sonuç bildirimiyle birlikte dönüştürür; oluşan dosyaları verir.</summary>
    public static async Task<List<string>> ConvertWithToastAsync(IReadOnlyList<string> videos)
    {
        var made = new List<string>();
        if (!File.Exists(FfmpegPath))
        {
            ToastWindow.Show(L.T("GIF için ffmpeg gerekiyor"), L.T("İndirici'yi açıp \"araçları kur\" adımını tamamla."));
            return made;
        }
        ToastWindow.Show(L.T("GIF hazırlanıyor"), L.T("Videonun uzunluğuna göre biraz sürebilir."));
        foreach (var video in videos)
            if (await ToGifAsync(video) is { } gif) made.Add(gif);
        ToastWindow.Show(made.Count > 0 ? L.T("GIF hazır") : L.T("GIF yapılamadı"),
            made.Count == 1 ? L.F($"{Path.GetFileName(made[0])} videonun yanında oluşturuldu.")
            : made.Count > 1 ? L.F($"{made.Count} GIF oluşturuldu.") : L.T("Video okunamadı ya da yeni dosya yazılamadı."));
        return made;
    }
}

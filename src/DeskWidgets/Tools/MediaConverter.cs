using System.Diagnostics;
using System.IO.Compression;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Ses çıkarma / çevirme (İndirici'nin ffmpeg'i ile), videoyu MP4 yapma ve ZIP'e sıkıştırma.
/// Kaynaklar değişmez, hiçbir dosyanın üzerine yazılmaz.
/// </summary>
public static class MediaConverter
{
    private static readonly string[] AudioTypes = { ".mp3", ".wav", ".m4a", ".aac", ".flac", ".ogg", ".opus", ".wma" };

    public static bool IsAudio(string path) => File.Exists(path) && AudioTypes.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>"mp3", "m4a" ya da "wav" olarak yeni dosya; olmazsa null.</summary>
    public static async Task<string?> ToAudioAsync(string source, string format, string? ffmpeg = null)
    {
        ffmpeg ??= GifConverter.FfmpegPath;
        if (!File.Exists(ffmpeg) || !File.Exists(source)) return null;
        var folder = Path.GetDirectoryName(Path.GetFullPath(source))!;
        var temp = FileConverter.TempPath(folder, "." + format);
        var info = new ProcessStartInfo(ffmpeg) { CreateNoWindow = true, UseShellExecute = false };
        var codec = format switch { "mp3" => new[] { "-c:a", "libmp3lame", "-q:a", "2" }, "m4a" => new[] { "-c:a", "aac", "-b:a", "256k" }, _ => new[] { "-c:a", "pcm_s16le" } };
        foreach (var argument in new[] { "-v", "error", "-n", "-i", source, "-vn", "-map", "0:a:0" }.Concat(codec).Append(temp))
            info.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(info)!;
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(20));
            try { await process.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException) { process.Kill(); await process.WaitForExitAsync(); }
            if (process.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0) return null;
            var path = FileConverter.UniquePath(Path.Combine(folder, Path.GetFileNameWithoutExtension(source) + "." + format));
            File.Move(temp, path);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Ses dönüştürülemedi", ex);
            return null;
        }
        finally
        {
            FileConverter.Discard(temp);
        }
    }

    /// <summary>Dosya ve klasörleri tek ZIP yapar (<paramref name="into"/> yoksa ilk öğenin yanında); olmazsa null.</summary>
    public static string? Zip(IReadOnlyList<string> sources, string? into = null)
    {
        var items = sources.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (items.Count == 0) return null;
        var first = Path.TrimEndingDirectorySeparator(Path.GetFullPath(items[0]));
        if ((into ?? Path.GetDirectoryName(first)) is not { } folder) return null;
        var name = items.Count > 1 ? "Arşiv" : Directory.Exists(first) ? Path.GetFileName(first) : Path.GetFileNameWithoutExtension(first);
        var temp = FileConverter.TempPath(folder, ".zip");
        try
        {
            Directory.CreateDirectory(folder);
            using (var archive = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in items)
                {
                    // Farklı klasörlerden aynı adlı iki öğe birbirini gizlemesin.
                    var entry = Path.GetFileName(Path.TrimEndingDirectorySeparator(item));
                    for (int n = 2; !used.Add(entry); n++)
                        entry = $"{Path.GetFileNameWithoutExtension(item)} ({n}){Path.GetExtension(item)}";
                    if (File.Exists(item)) archive.CreateEntryFromFile(item, entry);
                    else
                        foreach (var file in Directory.EnumerateFiles(item, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                            // Yazılmakta olan arşiv kendi içine alınmaz.
                            if (!Path.GetFileName(file).StartsWith(FileConverter.TempPrefix, StringComparison.Ordinal))
                                archive.CreateEntryFromFile(file, entry + "/" + Path.GetRelativePath(item, file).Replace('\\', '/'));
                }
            }
            var path = FileConverter.UniquePath(Path.Combine(folder, name + ".zip"));
            File.Move(temp, path);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Logger.Error("ZIP yapılamadı", ex);
            return null;
        }
        finally
        {
            FileConverter.Discard(temp);
        }
    }

    /// <summary>"mp3" / "m4a" / "wav" / "mp4" / "zip" işini yapar, bildirimle söyler, oluşan dosyaları verir.</summary>
    public static async Task<List<string>> ConvertWithToastAsync(IReadOnlyList<string> sources, string format)
    {
        var made = new List<string>();
        if (format != "zip" && !File.Exists(GifConverter.FfmpegPath))
        {
            ToastWindow.Show(L.T("Dönüştürme için ffmpeg gerekiyor"), L.T("İndirici'yi açıp \"araçları kur\" adımını tamamla."));
            return made;
        }
        ToastWindow.Show(L.T("Dönüştürülüyor…"), L.T("Dosyanın boyutuna göre biraz sürebilir."));
        if (format == "zip")
        {
            if (await Task.Run(() => Zip(sources)) is { } zip) made.Add(zip);
        }
        else
            foreach (var source in sources)
            {
                var path = format == "mp4" ? await VideoConverter.ToH264Async(source, GifConverter.FfmpegPath) : await ToAudioAsync(source, format);
                if (path is not null) made.Add(path);
            }
        FileConverter.ReportConverted(made);
        return made;
    }
}

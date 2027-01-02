using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

// Ayarlarda sayı olarak saklandığı için yeni değerler sona eklenir.
public enum DownloadFormat { Best, P1080, P720, P480, Mp3, M4a, P2160, P1440 }

/// <summary>Sürmekte ya da bitmiş tek bir indirme. Değişiklikleri <see cref="Changed"/> ile bildirir.</summary>
public sealed class DownloadJob
{
    public required string Url { get; init; }
    public required DownloadFormat Format { get; init; }
    public required string Folder { get; init; }
    /// <summary>Tarayıcıdan yakalanan akışlar için: sayfanın adresi, tarayıcı kimliği ve dosya adı.</summary>
    public string? Referer { get; init; }
    public string? UserAgent { get; init; }
    public string? Name { get; init; }
    public bool Subtitles { get; init; }
    public string Title { get; set; } = "";
    public string Status { get; set; } = "Hazırlanıyor…";
    public double Percent { get; set; }
    public bool Finished { get; set; }
    public bool Failed { get; set; }
    public string? File { get; set; }
    public CancellationTokenSource Cancel { get; } = new();
    public event Action? Changed;
    public void Notify() => Changed?.Invoke();
}

/// <summary>
/// Video ve ses indirme: işi yt-dlp yapar; birleştirme ve dönüştürme için FFmpeg, YouTube için Deno gerekir.
/// Üçü de ilk kullanımda resmi GitHub sürümlerinden indirilir ve SHA-256 ile doğrulanır.
/// </summary>
public static class Downloader
{
    public static string ToolsFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskWidgets", "araclar");

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(20) };

    private sealed record Package(string Name, string Url, string Sums, string[] Files);

    private static readonly Package[] Packages =
    {
        new("yt-dlp", "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe",
            "https://github.com/yt-dlp/yt-dlp/releases/latest/download/SHA2-256SUMS", new[] { "yt-dlp.exe" }),
        new("FFmpeg", "https://github.com/yt-dlp/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-win64-gpl.zip",
            "https://github.com/yt-dlp/FFmpeg-Builds/releases/latest/download/checksums.sha256", new[] { "ffmpeg.exe", "ffprobe.exe" }),
        new("Deno", "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip",
            "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip.sha256sum", new[] { "deno.exe" }),
    };

    /// <summary>Uygulama açıkken başlatılan indirmeler; pencere kapansa da sürerler.</summary>
    public static List<DownloadJob> Jobs { get; } = new();

    /// <summary>Yeni indirme listeye eklendiğinde (arayüz iş parçacığında).</summary>
    public static event Action<DownloadJob>? Added;

    /// <summary>İndirmeyi listeye ekleyip çalıştırır; bitince haber verir. Arayüz iş parçacığından çağrılır.</summary>
    public static async Task StartAsync(DownloadJob job)
    {
        if (FindActive(job) is not null) { job.Cancel.Dispose(); return; }
        Jobs.Insert(0, job);
        Added?.Invoke(job);
        await RunAsync(job);
        if (!job.Failed) ToastWindow.Show(L.T("İndirme bitti"), Path.GetFileName(job.File) ?? "");
    }

    public static DownloadJob? FindActive(DownloadJob request) => Jobs.FirstOrDefault(job => !job.Finished &&
        job.Format == request.Format && job.Subtitles == request.Subtitles &&
        string.Equals(job.Folder, request.Folder, StringComparison.OrdinalIgnoreCase) && job.Url == request.Url);

    public static bool ToolsReady => Packages.All(p => p.Files.All(f => File.Exists(Path.Combine(ToolsFolder, f))));

    public static bool IsWebUrl(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" && uri.Host.Contains('.');

    // ---- Araçlar ----

    public static async Task InstallAsync(IProgress<(string Text, double Percent)> progress, CancellationToken cancel, bool ffmpegOnly=false)
    {
        Directory.CreateDirectory(ToolsFolder);
        foreach (var package in Packages)
        {
            if (ffmpegOnly && package.Name!="FFmpeg") continue;
            if (package.Files.All(f => File.Exists(Path.Combine(ToolsFolder, f)))) continue;
            var fileName = package.Url[(package.Url.LastIndexOf('/') + 1)..];
            var part = Path.Combine(ToolsFolder, fileName + ".part");
            try
            {
                var expected = Checksum(await Http.GetStringAsync(package.Sums, cancel), fileName)
                               ?? throw new InvalidDataException(L.F($"{package.Name} için sağlama toplamı bulunamadı."));
                await FetchAsync(package.Url, part, p => progress.Report(($"{package.Name} indiriliyor", p)), cancel);
                progress.Report(($"{package.Name} doğrulanıyor", 100));
                await using (var stream = File.OpenRead(part))
                {
                    var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancel));
                    if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(L.F($"{package.Name} indirmesi bozuk: sağlama toplamı tutmadı."));
                }
                if (!fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    File.Move(part, Path.Combine(ToolsFolder, package.Files[0]), overwrite: true);
                    continue;
                }
                using var zip = ZipFile.OpenRead(part);
                foreach (var wanted in package.Files)
                {
                    var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                                ?? throw new InvalidDataException(L.F($"{package.Name} arşivinde {wanted} yok."));
                    var temp = Path.Combine(ToolsFolder, wanted + ".tmp");
                    entry.ExtractToFile(temp, overwrite: true);
                    File.Move(temp, Path.Combine(ToolsFolder, wanted), overwrite: true);
                }
            }
            finally
            {
                // Yalnızca kendi indirdiğimiz geçici dosya silinir.
                if (File.Exists(part)) File.Delete(part);
            }
        }
    }

    /// <summary>Sağlama dosyasından adı geçen satırın SHA-256'sı; dosyada tek bir toplam varsa o.</summary>
    public static string? Checksum(string sums, string fileName)
    {
        var hex = new Regex(@"\b[0-9a-fA-F]{64}\b");
        foreach (var line in sums.Split('\n'))
        {
            var fields = line.Split(new[] { ' ', '\t', '\r', '*' }, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length == 2 && fields[1] == fileName && hex.IsMatch(fields[0])) return fields[0];
        }
        var all = hex.Matches(sums);
        return all.Count == 1 ? all[0].Value : null;
    }

    private static async Task FetchAsync(string url, string path, Action<double> progress, CancellationToken cancel)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? 0, done = 0;
        await using var source = await response.Content.ReadAsStreamAsync(cancel);
        await using var target = File.Create(path);
        var buffer = new byte[1 << 16];
        double shown = -1;
        int read;
        while ((read = await source.ReadAsync(buffer, cancel)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancel);
            done += read;
            double percent = total > 0 ? Math.Floor(100.0 * done / total) : 0;
            if (percent != shown) progress(shown = percent);
        }
    }

    // ---- İndirme ----

    /// <summary>yt-dlp'ye verilecek bağımsız değişkenler. Bağlantı "--" sonrasında verilir; seçenek sanılamaz.</summary>
    public static List<string> Arguments(string url, DownloadFormat format, string tools, string staging,
        string? referer = null, string? userAgent = null, string? name = null, bool subtitles = false)
    {
        var args = new List<string>
        {
            "--ignore-config", "--no-playlist", "--newline", "--progress", "--no-simulate", "--encoding", "utf-8", "--windows-filenames",
            "--ffmpeg-location", tools, "--js-runtimes", "deno:" + Path.Combine(tools, "deno.exe"),
            "--print", "before_dl:TITLE|%(title)s",
            "--progress-template", "download:PROGRESS|%(progress._percent_str)s|%(progress._speed_str)s|%(progress._eta_str)s",
            "-P", staging, "-o", name is { } wanted && SafeName(wanted) is { Length: > 0 } safe ? safe.Replace("%", "%%") + ".%(ext)s" : "%(title).120B.%(ext)s",
        };
        switch (format)
        {
            case DownloadFormat.Mp3:
                args.AddRange(new[] { "-x", "--audio-format", "mp3", "--audio-quality", "0", "--embed-metadata" });
                break;
            case DownloadFormat.M4a:
                args.AddRange(new[] { "-f", "ba[ext=m4a]/ba/b", "-x", "--audio-format", "m4a", "--embed-metadata" });
                break;
            default:
                // H.264 + AAC her oynatıcıda açılır; istenen çözünürlükte yoksa en yakını alınır.
                var height = format switch
                {
                    DownloadFormat.P2160 => "res:2160", DownloadFormat.P1440 => "res:1440", DownloadFormat.P1080 => "res:1080",
                    DownloadFormat.P720 => "res:720", DownloadFormat.P480 => "res:480", _ => "res",
                };
                // Kare hızı kodekten önce gelir: 60 fps varsa o alınır.
                args.AddRange(new[] { "-f", "bv*+ba/b", "-S", height + ",fps,vcodec:h264,acodec:m4a", "--merge-output-format", "mp4", "--remux-video", "mp4" });
                // Altyazı alınamazsa video yine de insin.
                if (subtitles) args.AddRange(new[] { "--write-subs", "--write-auto-subs", "--sub-langs", "tr,en", "--convert-subs", "srt", "--embed-subs", "--ignore-errors" });
                break;
        }
        if (referer is not null) args.AddRange(new[] { "--referer", referer });
        if (userAgent is not null) args.AddRange(new[] { "--user-agent", userAgent });
        args.Add("--");
        args.Add(url.Trim());
        return args;
    }

    /// <summary>Sayfa başlığını dosya adı olabilecek hale getirir.</summary>
    public static string SafeName(string title)
    {
        var clean = new string(title.Select(c => char.IsControl(c) || Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c).ToArray());
        clean = Regex.Replace(clean, @"\s+", " ").Trim(' ', '.');
        return clean.Length > 100 ? clean[..100].TrimEnd() : clean;
    }

    /// <summary>"PROGRESS| 42.0%|  3.1MiB/s|00:12" satırını çözer.</summary>
    public static (double Percent, string Speed, string Eta)? ParseProgress(string line)
    {
        if (!line.StartsWith("PROGRESS|", StringComparison.Ordinal)) return null;
        var fields = line.Split('|');
        if (fields.Length < 4 || !double.TryParse(fields[1].Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var percent)) return null;
        return (percent, fields[2].Trim(), fields[3].Trim());
    }

    /// <summary>Klasörde aynı ad varsa "ad (2).uzantı" biçiminde boş bir ad verir; hiçbir dosyanın üzerine yazılmaz.</summary>
    public static string Unique(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        for (int i = 2; File.Exists(path) || Directory.Exists(path); i++)
            path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        return path;
    }

    public static async Task RunAsync(DownloadJob job)
    {
        if (VideoLinks.IsIncompleteVideoAddress(job.Url))
        {
            job.Failed = job.Finished = true;
            job.Status = L.T("Tam video bağlantısı gerekli. Ana sayfa yerine videonun kendi bağlantısını kullan.");
            job.Notify(); return;
        }
        var cancel = job.Cancel.Token;
        // Parçalar ayrı bir klasörde birikir; yalnızca biten dosya hedefe taşınır.
        var staging = Path.Combine(ToolsFolder, "gecici", Guid.NewGuid().ToString("N"));
        var error = "";
        var subtitleError = false;
        try
        {
            Directory.CreateDirectory(staging);
            var info = new ProcessStartInfo(Path.Combine(ToolsFolder, "yt-dlp.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var argument in Arguments(job.Url, job.Format, ToolsFolder, staging, job.Referer, job.UserAgent, job.Name, job.Subtitles)) info.ArgumentList.Add(argument);
            using var process = new Process { StartInfo = info };
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not { } line) return;
                if (line.StartsWith("TITLE|", StringComparison.Ordinal)) job.Title = line[6..];
                else if (ParseProgress(line) is var (percent, speed, eta))
                {
                    job.Percent = percent;
                    job.Status = percent >= 100 ? "İşleniyor…" : L.Language=="en" ? $"{percent:0}%  ·  {speed}  ·  {eta} left" : $"%{percent:0}  ·  {speed}  ·  kalan {eta}";
                }
                else if (line.StartsWith('[') && line.Contains("Merg", StringComparison.Ordinal)) job.Status = "Ses ve görüntü birleştiriliyor…";
                else if (line.StartsWith("[ExtractAudio]", StringComparison.Ordinal)) job.Status = "Sese dönüştürülüyor…";
                else return;
                job.Notify();
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data?.Contains("Unable to download video subtitles", StringComparison.Ordinal) == true) subtitleError = true;
                if (e.Data?.StartsWith("ERROR:", StringComparison.Ordinal) != true) return;
                if (e.Data.Contains("subtitle", StringComparison.OrdinalIgnoreCase)) subtitleError = true;
                else error = e.Data[6..].Trim();
            };
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            try
            {
                await process.WaitForExitAsync(cancel);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
                throw;
            }
            var onlySubtitles = subtitleError && error.Length == 0;
            if (process.ExitCode != 0 && !onlySubtitles) throw new InvalidOperationException(error.Length > 0 ? error : $"yt-dlp {process.ExitCode} koduyla çıktı.");

            var files = Directory.GetFiles(staging).Where(f => Path.GetExtension(f) is not (".part" or ".ytdl")).ToList();
            static bool IsSubtitle(string file) => Path.GetExtension(file) is ".srt" or ".vtt";
            if (files.All(IsSubtitle)) throw new InvalidOperationException("İndirilen dosya bulunamadı.");
            Directory.CreateDirectory(job.Folder);
            foreach (var file in files)
            {
                var target = Unique(job.Folder, Path.GetFileName(file));
                File.Move(file, target);
                if (!IsSubtitle(file)) job.File = target;
            }
            job.Percent = 100;
            job.Status = "Bitti  ·  " + Path.GetFileName(job.File) + (onlySubtitles ? "  ·  altyazı alınamadı" : "");
        }
        catch (OperationCanceledException)
        {
            job.Status = "İptal edildi";
            job.Failed = true;
        }
        catch (Exception ex)
        {
            Logger.Error("İndirme başarısız", ex);
            job.Status = ex.Message;
            job.Failed = true;
        }
        finally
        {
            try
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            }
            catch (IOException ex)
            {
                Logger.Error("Geçici indirme klasörü silinemedi", ex);
            }
            job.Finished = true;
            job.Notify();
        }
    }

    /// <summary>Siteler değiştikçe yt-dlp'nin yenilenmesi gerekir.</summary>
    public static async Task<string> UpdateAsync()
    {
        var info = new ProcessStartInfo(Path.Combine(ToolsFolder, "yt-dlp.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
        };
        info.ArgumentList.Add("--update");
        using var process = Process.Start(info)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        var last = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
        return process.ExitCode != 0 ? "Güncellenemedi." : last.Contains("up to date", StringComparison.OrdinalIgnoreCase) ? "yt-dlp zaten güncel." : "yt-dlp güncellendi.";
    }

    /// <summary>Uygulama kapanırken süren indirmeler durdurulur.</summary>
    public static void CancelAll()
    {
        foreach (var job in Jobs.Where(j => !j.Finished)) job.Cancel.Cancel();
    }
}

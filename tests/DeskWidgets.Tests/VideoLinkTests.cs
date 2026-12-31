using System.Text.Json;
using DeskWidgets.Core;
using DeskWidgets.Tools;

internal static class VideoLinkTests
{
    public static void Run(Action<string, bool, string> verify)
    {
        void Check(string message, bool ok) => verify("Video bağlantısı: " + message, ok, "");
        const string complete = "https://www.youtube.com/shorts/clip_A-1?feature=share&t=3";
        string Message(string url) => JsonSerializer.Serialize(new { url, format = "1080", subtitles = true });
        Check("tam Shorts adresi ve sorgu parametreleri korunur", BrowserBridge.Parse(Message(complete)) is { } request && request.Url == complete && request.Subtitles);
        Check("video kimliği sorguda ilk sırada olmak zorunda değil", BrowserBridge.Parse(Message("https://www.youtube.com/watch?list=sample&v=clip_A-1&t=3")) is not null);
        foreach (var url in new[] { "https://youtube.com/", "https://www.youtube.com/feed/subscriptions", "https://www.youtube.com/shorts/",
            "https://www.youtube.com/watch?list=sample", "https://www.youtube.com/playlist?list=sample", "https://youtu.be/", "https://www.youtube.com/embed/videoseries?list=sample" })
            Check("ana sayfa/liste köprüden geçmez: " + url, BrowserBridge.Parse(Message(url)) is null);
        Check("embed, live ve kısa adresler desteklenir", new[] { "https://www.youtube.com/embed/clip_A-1", "https://www.youtube.com/live/clip_A-1", "https://youtu.be/clip_A-1?t=2" }.All(url => BrowserBridge.Parse(Message(url)) is not null));
        Check("genel akış adresinin imzalı sorgusu değiştirilmez", BrowserBridge.Parse(Message("https://cdn.example/video.m3u8?signature=sample%2Fvalue&expires=123"))?.Url == "https://cdn.example/video.m3u8?signature=sample%2Fvalue&expires=123");
        Check("JSON nesnesi olmayan iletiler reddedilir", new[] { "null", "[]", "true", "1", "\"url\"" }.All(value => BrowserBridge.Parse(value) is null));
        var language = DeskWidgets.Core.Localization.Language;
        try
        {
            DeskWidgets.Core.Localization.Use("en");
            Check("protokol anahtarları arayüz dilinden bağımsızdır", BrowserBridge.Parse(Message(complete))?.Url == complete);
        }
        finally { DeskWidgets.Core.Localization.Use(language); }
        string folder = Path.Combine(Path.GetTempPath(), "dw-no-download-" + Guid.NewGuid().ToString("N"));
        var job = new DownloadJob { Url = "https://www.youtube.com/", Folder = folder, Format = DownloadFormat.P1080 };
        Downloader.RunAsync(job).GetAwaiter().GetResult();
        Check("eski hatalı istekte araç/indirme başlatmadan açıklayıcı hata verir", job.Failed && job.Finished && job.File is null && !Directory.Exists(folder) && job.Status.Contains("bağlantı"));
        job.Cancel.Dispose();
        var active = new DownloadJob { Url = complete, Folder = folder, Format = DownloadFormat.P1080 };
        var duplicate = new DownloadJob { Url = complete, Folder = folder, Format = DownloadFormat.P1080 };
        Downloader.Jobs.Add(active);
        try
        {
            Downloader.StartAsync(duplicate).GetAwaiter().GetResult();
            Check("aynı aktif indirme yeniden başlatılmaz", !Downloader.Jobs.Contains(duplicate) && !Directory.Exists(folder));
            var subtitles = new DownloadJob { Url = complete, Folder = folder, Format = DownloadFormat.P1080, Subtitles = true };
            Check("altyazı seçimi farklı olan iş bağımsızdır", Downloader.FindActive(subtitles) is null);
            subtitles.Cancel.Dispose();
            active.Finished = true;
            Check("bitmiş iş yeni indirmeyi engellemez", Downloader.FindActive(duplicate) is null);
        }
        finally { Downloader.Jobs.Remove(active); active.Cancel.Dispose(); duplicate.Cancel.Dispose(); }
    }
}

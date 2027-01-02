using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using DeskWidgets.Core;
using Microsoft.Win32;

namespace DeskWidgets.Tools;

/// <summary>Tarayıcı eklentisinin istediği indirme.</summary>
public sealed record BrowserRequest(string Url, DownloadFormat Format, string? Referer, string? UserAgent, string? Title, bool Subtitles = false);

/// <summary>
/// Tarayıcı eklentisi ile uygulama arasındaki köprü. Tarayıcı DeskWidgets.exe'yi "yerel ileti sunucusu" olarak başlatır;
/// o kısa ömürlü süreç isteği adlandırılmış bir kanaldan açık olan uygulamaya iletir. Ağ portu açılmaz; yalnızca
/// bizim eklentimizin kimliği sunucuyu başlatabilir, kanala da yalnızca aynı Windows kullanıcısı bağlanabilir.
/// </summary>
public static class BrowserBridge
{
    public const string HostName = "com.deskwidgets.downloader";
    /// <summary>Eklenti kimliği manifest.json'daki "key" alanından türer.</summary>
    public const string ExtensionId = "dfdleohiogjgfibblnmmoboibckdjicj";
    private const string Origin = $"chrome-extension://{ExtensionId}/";
    private const int MaxMessage = 64 * 1024;

    private static readonly string PipeName = "DeskWidgets.Browser." + Environment.UserName;

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskWidgets", "tarayici");

    public static string ExtensionFolder => Path.Combine(Folder, "eklenti");

    public static bool IsHostLaunch(string[] args) => args.Any(a => a == Origin);

    // ---- Tarayıcının başlattığı süreç ----

    /// <summary>Tarayıcıdan gelen iletileri (4 bayt uzunluk + JSON) açık uygulamaya aktarır.</summary>
    public static void RunHost()
    {
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        var header = new byte[4];
        while (input.ReadAtLeast(header, 4, throwOnEndOfStream: false) == 4)
        {
            int length = BitConverter.ToInt32(header);
            if (length is <= 0 or > MaxMessage) return;
            var body = new byte[length];
            if (input.ReadAtLeast(body, length, throwOnEndOfStream: false) != length) return;

            var reply = Forward(Encoding.UTF8.GetString(body), PipeName);
            var bytes = Encoding.UTF8.GetBytes(reply);
            output.Write(BitConverter.GetBytes(bytes.Length));
            output.Write(bytes);
            output.Flush();
        }
    }

    internal static string Forward(string message, string pipeName)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
                pipe.Connect(attempt == 0 ? 500 : 15000);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                writer.WriteLine(message.ReplaceLineEndings(" "));
                return reader.ReadLine() ?? Reply(false, "DeskWidgets yanıt vermedi.");
            }
            catch (TimeoutException) when (attempt == 0)
            {
                // Uygulama kapalı: Gezgin üzerinden açılır ki tarayıcı sunucuyu kapatınca onu da kapatmasın.
                System.Diagnostics.Process.Start("explorer.exe", $"\"{Environment.ProcessPath}\"");
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
            {
                Logger.Error("Tarayıcı isteği iletilemedi", ex);
                break;
            }
        }
        return Reply(false, "DeskWidgets'a ulaşılamadı.");
    }

    public static string Reply(bool ok, string text) => JsonSerializer.Serialize(new { ok, text });

    // ---- Açık uygulama ----

    /// <summary>İstekleri sırayla dinler. <paramref name="handle"/> yanıt metnini döndürür.</summary>
    public static void Listen(Func<BrowserRequest, Task<string>> handle) => Listen(PipeName,
        line => Parse(line) is { } request ? handle(request) : Task.FromResult(Reply(false, "Geçersiz istek.")));

    /// <summary>Bir kanaldaki tek satırlık iletileri sırayla dinler.</summary>
    internal static async void Listen(string pipeName, Func<string, Task<string>> handle)
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
                var line = await reader.ReadLineAsync(timeout.Token);
                var reply = line is not null ? await handle(line) : Reply(false, "Geçersiz istek.");
                await writer.WriteLineAsync(reply);
                pipe.WaitForPipeDrain();
            }
            catch (Exception ex)
            {
                Logger.Error("Tarayıcı köprüsü", ex);
                await Task.Delay(2000);
            }
        }
    }

    /// <summary>İletiyi denetleyerek çözer: yalnızca web bağlantıları ve bilinen biçimler kabul edilir.</summary>
    public static BrowserRequest? Parse(string json)
    {
        if (json.Length > MaxMessage) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string? Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
                // Satır sonu ve denetim karakterleri HTTP başlığına ya da dosya adına sızmasın.
                ? new string(v.GetString()!.Where(c => !char.IsControl(c)).ToArray()).Trim()
                : null;
            if (Text("url") is not { } url || !Downloader.IsWebUrl(url) || VideoLinks.IsIncompleteVideoAddress(url)) return null;
            var format = Text("format") switch
            {
                "best" => DownloadFormat.Best, "2160" => DownloadFormat.P2160, "1440" => DownloadFormat.P1440, "1080" => DownloadFormat.P1080, "720" => DownloadFormat.P720,
                "480" => DownloadFormat.P480, "mp3" => DownloadFormat.Mp3, "m4a" => DownloadFormat.M4a, _ => (DownloadFormat?)null,
            };
            if (format is null) return null;
            var referer = Text("referer") is { } r && Downloader.IsWebUrl(r) ? r : null;
            var agent = Text("userAgent") is { Length: > 0 and < 400 } a ? a : null;
            var title = Text("title") is { Length: > 0 } t ? t[..Math.Min(t.Length, 150)] : null;
            var subtitles = root.TryGetProperty("subtitles", out var wanted) && wanted.ValueKind == JsonValueKind.True;
            return new BrowserRequest(url, format.Value, referer, agent, title, subtitles);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ---- Kurulum ----

    /// <summary>
    /// Eklenti dosyalarını çıkarır ve yerel ileti sunucusunu Chrome (Opera da bunu okur) ile Edge'e tanıtır.
    /// Yalnızca geçerli kullanıcının kayıt defterine yazılır. Eklentiyi tarayıcıya kullanıcı yükler.
    /// </summary>
    public static void Install()
    {
        Directory.CreateDirectory(ExtensionFolder);
        var assembly = typeof(BrowserBridge).Assembly;
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.StartsWith("BrowserExtension.", StringComparison.Ordinal)))
        {
            using var source = assembly.GetManifestResourceStream(resource)!;
            using var target = File.Create(Path.Combine(ExtensionFolder, resource["BrowserExtension.".Length..]));
            source.CopyTo(target);
        }

        var manifest = Path.Combine(Folder, HostName + ".json");
        File.WriteAllText(manifest, JsonSerializer.Serialize(new
        {
            name = HostName,
            description = "DeskWidgets indirici",
            path = Environment.ProcessPath,
            type = "stdio",
            allowed_origins = new[] { Origin },
        }));
        foreach (var browser in new[] { @"Software\Google\Chrome", @"Software\Microsoft\Edge", @"Software\Chromium" })
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"{browser}\NativeMessagingHosts\{HostName}");
            key.SetValue(null, manifest);
        }
    }
}

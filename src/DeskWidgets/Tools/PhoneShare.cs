using System.IO.Pipes;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Tek bir dosyayı (ya da metni) aynı ağdaki telefona verir. Yalnızca pencere açıkken dinler, adres rastgele bir anahtar taşır,
/// dosya bir kez eksiksiz indirilince ya da süre dolunca kapanır. Bilgisayardan başka hiçbir şey okunamaz.
/// </summary>
public sealed partial class PhoneShare : IDisposable
{
    private static readonly TimeSpan Life = TimeSpan.FromMinutes(10);
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly string _path;
    private readonly string? _redirect;
    private readonly bool _text;
    private readonly string _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();

    public string Url { get; }
    /// <summary>Dosya eksiksiz gönderildi.</summary>
    public event Action? Sent;

    internal PhoneShare(string path, IPAddress address, bool text = false, string? redirect = null)
    {
        (_path, _text, _redirect) = (path, text, redirect);
        _listener = new TcpListener(address, 0);
        _listener.Start();
        Url = $"http://{address}:{((IPEndPoint)_listener.LocalEndpoint).Port}/{_token}";
        _ = AcceptAsync();
    }

    /// <summary>Ağ geçidi olan (gerçekten bir ağa bağlı) bağdaştırıcının IPv4 adresi.</summary>
    internal static IPAddress? LocalAddress() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .Select(n => n.GetIPProperties())
        .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
        .SelectMany(p => p.UnicastAddresses)
        .Select(a => a.Address)
        .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
                _ = ServeAsync(await _listener.AcceptTcpClientAsync(_stop.Token));
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException) { }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        try
        {
            var network = client.GetStream();
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            wait.CancelAfter(TimeSpan.FromSeconds(15));
            var buffer = new byte[16 * 1024];
            int length = 0, read, end = -1;
            // Başlıkların sonu gelene ya da sınır dolana kadar okunur.
            while (end < 0 && length < buffer.Length && (read = await network.ReadAsync(buffer.AsMemory(length), wait.Token)) > 0)
            {
                length += read;
                end = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
            }
            var lines = Encoding.ASCII.GetString(buffer, 0, end < 0 ? length : end).Split("\r\n");
            var request = lines[0].Split(' ');
            if (_inbox is not null)
            {
                if (request.Length < 2 || end < 0) return;
                var size = lines.FirstOrDefault(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                await ReceiveAsync(network, request[0], request[1], size is not null && long.TryParse(size.AsSpan(15), out var n) && n >= 0 ? n : -1,
                    buffer.AsMemory(end + 4, length - end - 4));
                return;
            }
            if (request.Length < 2 || request[0] is not ("GET" or "HEAD") || request[1] != "/" + _token)
            {
                await network.WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), _stop.Token);
                return;
            }
            if (_redirect is not null) // QR'a sığmayan uzun bağlantı: telefon asıl adrese yönlendirilir.
            {
                await network.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 302 Found\r\nLocation: {_redirect}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"), _stop.Token);
                if (request[0] == "GET") Sent?.Invoke();
                return;
            }
            await using var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            // Metin telefonda doğrudan görünsün (kopyalanabilsin); dosyalar indirilsin.
            var kind = _text ? "text/plain; charset=utf-8" : "application/octet-stream";
            var head = $"HTTP/1.1 200 OK\r\nContent-Type: {kind}\r\nContent-Length: {file.Length}\r\n" +
                       (_text ? "" : $"Content-Disposition: attachment; filename*=UTF-8''{Uri.EscapeDataString(Path.GetFileName(_path))}\r\n") +
                       "Connection: close\r\n\r\n";
            await network.WriteAsync(Encoding.ASCII.GetBytes(head), _stop.Token);
            if (request[0] == "HEAD") return;
            await file.CopyToAsync(network, _stop.Token);
            Sent?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or UnauthorizedAccessException)
        {
            if (!_stop.IsCancellationRequested) Logger.Error("Telefona gönderilemedi", ex);
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }

    // ---- Gönderilecek şeyi seçme ve pencere ----

    private static readonly string TempRoot = Path.Combine(Path.GetTempPath(), "DeskWidgets-telefon");

    /// <summary>QR'a doğrudan sığan en uzun metin (<see cref="QrCode"/> sürüm 6).</summary>
    private const int DirectBytes = 106;

    public static void ShowFor(string path) => _ = ShowForAsync(new[] { path });

    /// <summary>Tek dosya olduğu gibi gider; klasör ya da birden çok öğe önce geçici bir ZIP olur.</summary>
    public static async Task ShowForAsync(IReadOnlyList<string> sources)
    {
        var items = sources.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (items.Count == 0)
        {
            ToastWindow.Show(L.T("Telefona gönderilemiyor"), L.T("Gönderilecek dosya bulunamadı."));
            return;
        }
        if (items is [var single] && File.Exists(single))
        {
            Present(single, Path.GetFileName(single), temp: null);
            return;
        }
        var folder = NewTemp();
        ToastWindow.Show(L.T("Telefona gönder"), L.T("Dosyalar sıkıştırılıyor…"));
        if (await Task.Run(() => MediaConverter.Zip(items, folder)) is { } zip) Present(zip, Path.GetFileName(zip), folder);
        else
        {
            Discard(folder);
            ToastWindow.Show(L.T("Telefona gönderilemiyor"), L.T("Dosyalar sıkıştırılamadı."));
        }
    }

    /// <summary>Kısa metin ve bağlantı doğrudan QR'a yazılır (ağ gerekmez); uzunu aynı ağdan verilir.</summary>
    internal static void ShowText(string text)
    {
        var link = Downloader.IsWebUrl(text.Trim()) ? new Uri(text.Trim()).AbsoluteUri : null;
        var direct = link ?? text;
        if (Encoding.UTF8.GetByteCount(direct) <= DirectBytes)
        {
            Window(direct, link is null ? L.T("Metin") : link, L.T("Telefonun kamerasıyla kodu okut."), null, null);
            return;
        }
        var folder = NewTemp();
        var file = Path.Combine(folder, "metin.txt");
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, text, new UTF8Encoding(true));
        Present(file, link is null ? L.T("Metin") : L.T("Bağlantı"), folder, text: link is null, redirect: link);
    }

    /// <summary>Telefondan gelenlerin kaydedildiği klasör.</summary>
    private static readonly string InboxFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Telefondan");

    /// <summary>Telefonda yükleme sayfası açan QR penceresi.</summary>
    public static void Receive()
    {
        PhoneShare? share = null;
        try
        {
            if (LocalAddress() is { } address) share = Inbox(InboxFolder, address);
        }
        catch (SocketException ex) { Logger.Error("Paylaşım açılamadı", ex); }
        if (share is null)
        {
            ToastWindow.Show(L.T("Telefondan alınamıyor"), L.T("Bilgisayarın bir Wi-Fi ya da ağ bağlantısı olmalı."));
            return;
        }
        Window(share.Url, L.T("Telefondan al"), L.T("Telefon aynı Wi-Fi'deyken kamerayla kodu okut, açılan sayfadan dosyaları seç. İndirilenler\\Telefondan klasörüne kaydedilir."), share, null);
    }

    /// <summary>"Ne göndereyim?" penceresi: dosya, klasör ya da panodaki.</summary>
    public static void Choose()
    {
        var list = new StackPanel { Margin = new Thickness(0, 12, 0, 12) };
        var window = Dialogs.Create(null, L.T("Telefona gönder"), L.T("Telefona ne göndermek istiyorsun?"), list, "Kapat", null, defaultIsCancel: false);
        void Add(string text, Action pick, bool enabled = true)
        {
            var button = new Button { Content = text, Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(0, 0, 0, 6), IsEnabled = enabled };
            button.Click += (_, _) => { window.Close(); pick(); };
            list.Children.Add(button);
        }
        Add(L.T("Telefondan bilgisayara al…"), Receive);
        Add(L.T("Dosya seç…"), () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = L.T("Telefona gönder"), Multiselect = true };
            if (dialog.ShowDialog() == true) _ = ShowForAsync(dialog.FileNames);
        });
        Add(L.T("Klasör seç…"), () =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Telefona gönder") };
            if (dialog.ShowDialog() == true) _ = ShowForAsync(new[] { dialog.FolderName });
        });
        var (label, send) = FromClipboard();
        Add(label, send, label != L.T("Pano boş"));
        window.Show();
        window.Activate();
    }

    private static (string Label, Action Send) FromClipboard()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList().Cast<string>().ToList();
                return (L.F($"Kopyalanan dosyaları gönder ({files.Count})"), () => _ = ShowForAsync(files));
            }
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image)
                return (L.T("Panodaki resmi gönder"), () =>
                {
                    var folder = NewTemp();
                    Directory.CreateDirectory(folder);
                    var path = Path.Combine(folder, "pano.png");
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using (var stream = File.Create(path)) encoder.Save(stream);
                    Present(path, Path.GetFileName(path), folder);
                });
            if (Clipboard.ContainsText() && Clipboard.GetText() is { Length: > 0 } text)
                return (Downloader.IsWebUrl(text.Trim()) ? L.T("Panodaki bağlantıyı gönder") : L.F($"Panodaki metni gönder ({text.Length} karakter)"), () => ShowText(text));
        }
        catch (System.Runtime.InteropServices.ExternalException ex) { Logger.Error("Pano okunamadı", ex); }
        return (L.T("Pano boş"), () => { });
    }

    private static string NewTemp() => Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));

    /// <summary>Yalnızca bizim açtığımız geçici klasör silinir; kullanıcının dosyalarına dokunulmaz.</summary>
    private static void Discard(string? folder)
    {
        if (folder is null || !Directory.Exists(folder)) return;
        try { Directory.Delete(folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Logger.Error("Geçici dosya silinemedi", ex); }
    }

    /// <summary>Paylaşımı açar ve QR penceresini gösterir.</summary>
    private static void Present(string path, string name, string? temp, bool text = false, string? redirect = null)
    {
        PhoneShare? share = null;
        try
        {
            if (LocalAddress() is { } address) share = new PhoneShare(path, address, text, redirect);
        }
        catch (SocketException ex) { Logger.Error("Paylaşım açılamadı", ex); }
        if (share is null)
        {
            Discard(temp);
            ToastWindow.Show(L.T("Telefona gönderilemiyor"), L.T("Bilgisayarın bir Wi-Fi ya da ağ bağlantısı olmalı."));
            return;
        }
        Window(share.Url, name, L.T("Telefon aynı Wi-Fi'deyken kamerayla kodu okut. Windows güvenlik duvarı sorarsa izin vermen gerekir."), share, temp);
    }

    /// <summary>QR kodlu pencere; paylaşım varsa pencere kapanınca ya da süre dolunca biter.</summary>
    private static void Window(string code, string name, string hint, PhoneShare? share, string? temp)
    {
        var extra = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        extra.Children.Add(new Image { Source = QrCode.Draw(code), Width = 240, Height = 240, HorizontalAlignment = HorizontalAlignment.Center });
        var state = new TextBlock { FontSize = 12, Opacity = .7, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 12) };
        extra.Children.Add(state);
        bool incoming = share?._inbox is not null;
        var window = Dialogs.Create(null, incoming ? L.T("Telefondan al") : L.T("Telefona gönder"), name + "\n\n" + hint, extra, "Kapat", null, defaultIsCancel: false);
        if (share is not null)
        {
            var until = DateTime.Now + Life;
            int got = 0;
            share.Received += path => window.Dispatcher.BeginInvoke(() =>
            {
                until = DateTime.Now + Life;
                got++;
                Count();
                ToastWindow.Ask(L.T("Telefondan alındı"), Path.GetFileName(path),
                    ("Klasörü aç", false, () => System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"")));
            });
            share.TextReceived += text => window.Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    Clipboard.SetText(text);
                    ToastWindow.Show(L.T("Telefondan alındı"), L.T("Metin panoya kopyalandı."));
                }
                catch (System.Runtime.InteropServices.ExternalException ex) { Logger.Error("Pano yazılamadı", ex); }
            });
            var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            void Count()
            {
                var left = until - DateTime.Now;
                if (share.Busy) { until = DateTime.Now + Life; state.Text = L.T("Dosya alınıyor…"); }
                else if (left <= TimeSpan.Zero) window.Close();
                else if (got > 0) state.Text = L.F($"{got} dosya alındı");
                else state.Text = L.F($"Bağlantı {left:m\\:ss} sonra kapanır");
            }
            tick.Tick += (_, _) => Count();
            share.Sent += () => window.Dispatcher.BeginInvoke(() =>
            {
                window.Close();
                ToastWindow.Show(L.T("Telefona gönderildi"), name);
            });
            window.Closed += (_, _) => { tick.Stop(); share.Dispose(); Discard(temp); };
            Count();
            tick.Start();
        }
        window.Show();
        window.Activate();
    }

    // ---- Gezgin'in "Gönder" menüsü ----

    /// <summary>Gönder menüsünün başlattığı kısa ömürlü süreç bu bağımsız değişkenle gelir.</summary>
    public const string Argument = "--phone";

    private static readonly string PipeName = "DeskWidgets.Phone." + Environment.UserName;

    private static readonly string SendToLink = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "DeskWidgets QR.lnk");

    public static bool InExplorerMenu => File.Exists(SendToLink);

    /// <summary>Kullanıcının Gönder klasörüne tek bir kısayol koyar ya da kaldırır.</summary>
    public static void SetExplorerMenu(bool on)
    {
        try
        {
            if (!on) File.Delete(SendToLink);
            else
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                dynamic link = shell.CreateShortcut(SendToLink);
                link.TargetPath = Environment.ProcessPath;
                link.Arguments = Argument;
                link.Save();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            Logger.Error("Gönder menüsü değiştirilemedi", ex);
        }
    }

    /// <summary>Seçili yolları açık uygulamaya aktarır (uygulama kapalıysa açar).</summary>
    public static void Forward(IEnumerable<string> paths) =>
        BrowserBridge.Forward(JsonSerializer.Serialize(paths.Select(Path.GetFullPath)), PipeName);

    public static void Listen() => BrowserBridge.Listen(PipeName, line =>
    {
        var paths = ParsePaths(line);
        if (paths.Count > 0) _ = ShowForAsync(paths);
        return Task.FromResult(BrowserBridge.Reply(paths.Count > 0, ""));
    });

    internal static IReadOnlyList<string> ParsePaths(string line)
    {
        try { return JsonSerializer.Deserialize<string[]>(line)?.Where(p => Path.IsPathFullyQualified(p ?? "")).ToArray() ?? Array.Empty<string>(); }
        catch (JsonException) { return Array.Empty<string>(); }
    }
}

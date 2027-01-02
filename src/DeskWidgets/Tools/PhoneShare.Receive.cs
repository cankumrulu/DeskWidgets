using System.Net;
using System.Net.Sockets;
using System.Text;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Ters yön: telefon aynı adreste bir yükleme sayfası açar, dosyalar ham gövde olarak gelir. Yalnızca verilen
/// klasöre yazılır, var olan dosyanın üzerine yazılmaz, hiçbir şey kendiliğinden açılmaz.
/// </summary>
public sealed partial class PhoneShare
{
    private const int MaxText = 64 * 1024;
    private readonly string? _inbox;
    private int _receiving;

    /// <summary>Telefondan gelen dosyanın kaydedildiği yol.</summary>
    public event Action<string>? Received;
    public event Action<string>? TextReceived;

    /// <summary>Aktarım sürerken bağlantı süre dolumuyla kapatılmaz.</summary>
    internal bool Busy => _receiving > 0;

    /// <summary>Telefondan alma kipi.</summary>
    internal static PhoneShare Inbox(string folder, IPAddress address) => new(address, folder);

    private PhoneShare(IPAddress address, string folder)
    {
        (_path, _inbox) = ("", folder);
        _listener = new TcpListener(address, 0);
        _listener.Start();
        Url = $"http://{address}:{((IPEndPoint)_listener.LocalEndpoint).Port}/{_token}";
        _ = AcceptAsync();
    }

    /// <summary>İstek satırı alma kipine göre işlenir; <paramref name="body"/> başlıkla birlikte okunmuş gövde parçasıdır.</summary>
    private async Task ReceiveAsync(NetworkStream network, string method, string target, long length, ReadOnlyMemory<byte> body)
    {
        var root = "/" + _token;
        if (method is "GET" && target == root)
        {
            await ReplyAsync(network, "200 OK", "text/html; charset=utf-8", Page());
            return;
        }
        if (method != "POST" || length < 0 || !target.StartsWith(root + "/", StringComparison.Ordinal))
        {
            await ReplyAsync(network, "404 Not Found");
            return;
        }
        var action = target[(root.Length + 1)..];
        if (action == "text" && length <= MaxText)
        {
            using var text = new MemoryStream();
            await CopyBodyAsync(network, body, text, length);
            TextReceived?.Invoke(Encoding.UTF8.GetString(text.ToArray()));
            await ReplyAsync(network, "200 OK");
            return;
        }
        if (!action.StartsWith("file?name=", StringComparison.Ordinal))
        {
            await ReplyAsync(network, "404 Not Found");
            return;
        }

        Directory.CreateDirectory(_inbox!);
        if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(_inbox!))!).AvailableFreeSpace < length + 200_000_000)
        {
            await ReplyAsync(network, "507 Insufficient Storage");
            return;
        }
        var temp = FileConverter.TempPath(_inbox!);
        Interlocked.Increment(ref _receiving);
        try
        {
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20, useAsync: true))
                await CopyBodyAsync(network, body, file, length);
            var path = FileConverter.UniquePath(Path.Combine(_inbox!, SafeName(Uri.UnescapeDataString(action["file?name=".Length..]))));
            File.Move(temp, path);
            Received?.Invoke(path);
            await ReplyAsync(network, "200 OK");
        }
        finally
        {
            Interlocked.Decrement(ref _receiving);
            FileConverter.Discard(temp); // Yarım kalan aktarım iz bırakmaz.
        }
    }

    private async Task CopyBodyAsync(Stream network, ReadOnlyMemory<byte> first, Stream target, long length)
    {
        var start = first[..(int)Math.Min(first.Length, length)];
        await target.WriteAsync(start, _stop.Token);
        long left = length - start.Length;
        var buffer = new byte[1 << 20];
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        while (left > 0)
        {
            idle.CancelAfter(TimeSpan.FromSeconds(30)); // Telefon uykuya dalarsa sonsuza dek beklenmez.
            int read = await network.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), idle.Token);
            if (read == 0) throw new IOException("Aktarım yarıda kesildi.");
            await target.WriteAsync(buffer.AsMemory(0, read), _stop.Token);
            left -= read;
        }
    }

    private async Task ReplyAsync(Stream network, string status, string? type = null, string body = "")
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var head = $"HTTP/1.1 {status}\r\n" + (type is null ? "" : $"Content-Type: {type}\r\n") +
                   $"Content-Length: {bytes.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
        await network.WriteAsync(Encoding.ASCII.GetBytes(head), _stop.Token);
        await network.WriteAsync(bytes, _stop.Token);
    }

    /// <summary>Telefonun verdiği addan yalnızca güvenli bir dosya adı bırakır (yol, aygıt adı, geçersiz karakter yok).</summary>
    internal static string SafeName(string name)
    {
        name = name[(name.LastIndexOfAny(new[] { '/', '\\' }) + 1)..];
        var invalid = Path.GetInvalidFileNameChars();
        name = new string(name.Select(c => char.IsControl(c) || invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        if (name.Length == 0) return "dosya";
        if (name.Length > 150)
        {
            var extension = Path.GetExtension(name);
            if (extension.Length > 20) extension = "";
            name = name[..(150 - extension.Length)] + extension;
        }
        var stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        bool device = stem is "CON" or "PRN" or "AUX" or "NUL" ||
                      (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3]));
        return device ? "_" + name : name;
    }

    private static string Page()
    {
        static string Html(string text) => WebUtility.HtmlEncode(L.T(text));
        static string Script(string text) => System.Text.Json.JsonSerializer.Serialize(L.T(text));
        return $$"""
            <!doctype html><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>DeskWidgets</title>
            <style>
            body{font:17px system-ui,sans-serif;background:#17171c;color:#eee;margin:0;padding:24px;max-width:520px;margin:auto}
            label,button{display:block;width:100%;box-sizing:border-box;text-align:center;padding:18px;border-radius:16px;border:2px solid #52f0b8;background:#1f4d40;color:#fff;font-size:18px}
            input[type=file]{display:none}textarea{width:100%;box-sizing:border-box;margin:24px 0 8px;padding:12px;border-radius:12px;background:#262630;color:#fff;border:0;font:inherit}
            li{list-style:none;padding:8px 0;border-bottom:1px solid #333;word-break:break-all}ul{padding:0}progress{width:100%}
            </style>
            <h2>{{Html("Bilgisayara gönder")}}</h2>
            <label>{{Html("Dosya ya da fotoğraf seç")}}<input type="file" multiple id="files"></label>
            <ul id="list"></ul>
            <textarea id="text" rows="3" placeholder="{{Html("Ya da metin / bağlantı yapıştır")}}"></textarea>
            <button id="send">{{Html("Metni gönder")}}</button>
            <script>
            const base = location.pathname, list = document.getElementById('list');
            let queue = Promise.resolve();
            function upload(url, body, row, bar) {
              return new Promise(done => {
                const x = new XMLHttpRequest();
                const end = ok => { row.textContent = (ok ? '✓ ' : '✗ ') + row.dataset.name + (ok ? '' : ' — ' + {{Script("gönderilemedi")}}); done(ok); };
                x.open('POST', url);
                x.upload.onprogress = e => { if (bar && e.lengthComputable) bar.value = e.loaded / e.total; };
                x.onload = () => end(x.status === 200); x.onerror = () => end(false);
                x.send(body);
              });
            }
            function row(name, progress) {
              const li = document.createElement('li'); li.dataset.name = name; li.textContent = name;
              const bar = progress ? document.createElement('progress') : null;
              if (bar) { bar.max = 1; bar.value = 0; li.appendChild(bar); }
              list.appendChild(li); return [li, bar];
            }
            document.getElementById('files').onchange = e => {
              for (const file of e.target.files) {
                const [li, bar] = row(file.name, true);
                queue = queue.then(() => upload(base + '/file?name=' + encodeURIComponent(file.name), file, li, bar));
              }
              e.target.value = '';
            };
            document.getElementById('send').onclick = () => {
              const box = document.getElementById('text'), value = box.value;
              if (!value.trim()) return;
              const [li] = row({{Script("Metin")}}, false);
              queue = queue.then(() => upload(base + '/text', value, li, null)).then(ok => { if (ok) box.value = ''; });
            };
            </script>
            """;
    }
}

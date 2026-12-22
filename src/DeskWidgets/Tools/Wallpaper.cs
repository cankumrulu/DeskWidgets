using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Tools;

/// <summary>Image: Windows'un kendi duvar kâğıdı. Media ve Web: Chromium (WebView2). Legacy: Windows oynatıcısı.</summary>
public enum WallpaperKind { Image, Media, Legacy, Web }

/// <param name="Path">Listede ve ayarda tutulan yol (dosya ya da Wallpaper Engine'in project.json'u).</param>
/// <param name="File">Oynatılacak dosya.</param>
/// <param name="Properties">Web duvar kâğıdının varsayılan ayarları (project.json).</param>
public sealed record WallpaperSource(string Path, string File, WallpaperKind Kind, string Title, string Preview, string? Properties = null);

/// <summary>
/// Duvar kâğıdı: durağan resimler Windows'a verilir (uygulama kapalıyken de kalır, bellek harcamaz);
/// video, hareketli resim ve web sayfaları masaüstü simgelerinin arkasına yerleştirilen bir pencerede oynatılır.
/// Wallpaper Engine'in video ve web projeleri de açılır; "scene" türü o programa özel olduğu için açılamaz.
/// </summary>
public static class Wallpaper
{
    private static Host? _host;

    /// <summary>Hareketli duvar kâğıdı açılamadığında (arayüz iş parçacığında) açıklama.</summary>
    public static event Action<string>? Failed;

    /// <summary>Biçimi oynatılamayan son video; pencere bunu dönüştürmeyi önerir.</summary>
    public static string? Unplayable { get; private set; }

    public static WallpaperKind? KindOf(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" or ".png" or ".bmp" or ".tif" or ".tiff" => WallpaperKind.Image,
        ".gif" or ".webp" or ".apng" or ".avif" or ".mp4" or ".m4v" or ".mov" or ".mkv" or ".webm" or ".ogv" => WallpaperKind.Media,
        ".wmv" or ".avi" => WallpaperKind.Legacy,
        ".html" or ".htm" => WallpaperKind.Web,
        _ => null,
    };

    /// <summary>Dosyayı ya da Wallpaper Engine projesini çözer; açılamayacak türse null.</summary>
    public static WallpaperSource? Resolve(string path)
    {
        if (Directory.Exists(path)) path = System.IO.Path.Combine(path, "project.json");
        if (!File.Exists(path)) return null;
        if (!System.IO.Path.GetFileName(path).Equals("project.json", StringComparison.OrdinalIgnoreCase))
            return KindOf(path) is { } own ? new(path, path, own, System.IO.Path.GetFileNameWithoutExtension(path), path) : null;
        try
        {
            var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            string Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            // Projenin gösterdiği dosya kendi klasörünün dışına çıkamaz.
            string? Inside(string name)
            {
                if (name.Length == 0) return null;
                var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, name));
                return full.StartsWith(folder + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? full : null;
            }
            if (Text("type").ToLowerInvariant() is "scene" or "application") return null;
            if (Inside(Text("file")) is not { } file || KindOf(file) is not { } kind) return null;
            var properties = root.TryGetProperty("general", out var general) && general.ValueKind == JsonValueKind.Object
                && general.TryGetProperty("properties", out var p) && p.ValueKind == JsonValueKind.Object
                // Wallpaper Engine ayarları ada göre sıralı verir; bazı sayfalar bu sıraya güvenir.
                ? "{" + string.Join(",", p.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => JsonSerializer.Serialize(x.Name) + ":" + x.Value.GetRawText())) + "}"
                : null;
            var title = Text("title") is { Length: > 0 } t ? t : System.IO.Path.GetFileName(folder);
            return new(path, file, kind, title, Inside(Text("preview")) ?? file, properties);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            Logger.Error("Wallpaper Engine projesi okunamadı", ex);
            return null;
        }
    }

    /// <summary>Steam'deki Wallpaper Engine öğeleri; Steam yoksa null. Yalnızca project.json dosyaları okunur.</summary>
    public static (List<string> Usable, int Skipped)? EngineLibrary()
    {
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string steam || !Directory.Exists(steam)) return null;
        var libraries = new List<string> { System.IO.Path.GetFullPath(steam) };
        var list = System.IO.Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(list))
            libraries.AddRange(Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"([^\"]+)\"").Select(m => System.IO.Path.GetFullPath(m.Groups[1].Value.Replace(@"\\", @"\"))));

        var usable = new List<string>();
        var skipped = 0;
        foreach (var library in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = System.IO.Path.Combine(library, "steamapps");
            foreach (var folder in new[] { @"workshop\content\431960", @"common\wallpaper_engine\projects\defaultprojects", @"common\wallpaper_engine\projects\myprojects" })
            {
                var root = System.IO.Path.Combine(apps, folder);
                if (!Directory.Exists(root)) continue;
                foreach (var project in Directory.GetDirectories(root).Select(d => System.IO.Path.Combine(d, "project.json")).Where(File.Exists))
                {
                    if (Resolve(project) is not null) usable.Add(project);
                    else skipped++;
                }
            }
        }
        return (usable, skipped);
    }

    public static void Apply(WidgetManager manager, string path)
    {
        var settings = manager.Settings;
        if (Resolve(path) is not { } source) return;
        Unplayable = null;
        // İlk değişiklikten önceki duvar kâğıdı, geri dönebilmek için saklanır.
        settings.OriginalWallpaper ??= Current();
        settings.Wallpaper = path;
        manager.Save();
        Stop();
        if (source.Kind == WallpaperKind.Image) SetStatic(source.File);
        else Start(manager, source);
    }

    /// <summary>Uygulama açılırken hareketli duvar kâğıdını geri getirir (durağanı Windows zaten hatırlar).</summary>
    public static void Resume(WidgetManager manager)
    {
        if (manager.Settings.Wallpaper is { } path && Resolve(path) is { } source && source.Kind != WallpaperKind.Image)
            Start(manager, source);
    }

    /// <summary>DeskWidgets'ın koymadan önceki duvar kâğıdına döner.</summary>
    public static void Restore(WidgetManager manager)
    {
        Stop();
        var settings = manager.Settings;
        if (settings.OriginalWallpaper is { } original) SetStatic(original);
        settings.Wallpaper = null;
        settings.OriginalWallpaper = null;
        manager.Save();
    }

    /// <summary>Başka bir duvar kâğıdı uygulaması açıksa ikisi aynı anda çalışır; kullanıcı bunu bilmeli.</summary>
    public static bool OtherAppRunning => new[] { "wallpaper64", "wallpaper32", "Lively" }.Any(name => System.Diagnostics.Process.GetProcessesByName(name).Length > 0);

    /// <summary>Ses, sığdırma ya da duraklatma ayarı değişince.</summary>
    public static void Refresh() => _host?.Refresh();

    public static void Stop()
    {
        if (_host is null) return;
        _host.Dispose();
        _host = null;
    }

    private static void Start(WidgetManager manager, WallpaperSource source)
    {
        var ui = Application.Current.Dispatcher;
        _host = new Host(manager.Settings, source, message => ui.BeginInvoke(() =>
        {
            Stop();
            // Bozuk resim ya da web sayfası dönüştürülemez; kendi ürettiğimiz kopya da yeniden önerilmez.
            if (GifConverter.IsVideo(source.File) && !source.File.Contains(" (H264)", StringComparison.Ordinal))
            {
                Unplayable = source.Path;
                message += " Duvar kâğıdı penceresinden dönüştürebilirsin.";
            }
            manager.Settings.Wallpaper = null;
            manager.Save();
            Failed?.Invoke(message);
            ToastWindow.Show("Duvar kâğıdı açılamadı", message);
        }));
    }

    private static string Current()
    {
        var buffer = new StringBuilder(520);
        SystemParametersInfo(0x0073, buffer.Capacity, buffer, 0);
        return buffer.ToString();
    }

    private static void SetStatic(string path)
    {
        if (!SystemParametersInfo(0x0014, 0, new StringBuilder(path), 0x01 | 0x02))
            Logger.Error($"Duvar kâğıdı ayarlanamadı ({Marshal.GetLastWin32Error()})");
    }

    /// <summary>
    /// Hareketli duvar kâğıdının kendi iş parçacığı. Masaüstüne bağlanan pencere Explorer ile girdi kuyruğunu
    /// paylaşır; ayrı iş parçacığı, uygulama meşgulken masaüstünün takılmasını önler.
    /// </summary>
    private sealed class Host : IDisposable
    {
        private readonly AppSettings _settings;
        private readonly WallpaperSource _wallpaper;
        private readonly Action<string> _failed;
        private readonly List<Surface> _surfaces = new();
        private readonly Thread _thread;
        private Dispatcher? _dispatcher;
        private volatile bool _closed;
        private bool _locked;
        private DateTime _retryAt;

        public Host(AppSettings settings, WallpaperSource wallpaper, Action<string> failed)
        {
            (_settings, _wallpaper, _failed) = (settings, wallpaper, failed);
            _thread = new Thread(Run) { IsBackground = true, Name = "Wallpaper" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        private void Run()
        {
            // Explorer'ın penceresi ekran başına DPI kullanır; alt pencere de aynı ölçüyle konumlanmalı.
            SetThreadDpiAwarenessContext(new IntPtr(-4));
            SetThreadDpiHostingBehavior(1);
            _dispatcher = Dispatcher.CurrentDispatcher;
            // WebView2'nin beklemeleri bu iş parçacığına geri dönsün.
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(_dispatcher));
            if (_closed) return;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += (_, _) => Guard(Tick);
            SessionSwitchEventHandler session = (_, e) => _locked = e.Reason == SessionSwitchReason.SessionLock
                || (_locked && e.Reason != SessionSwitchReason.SessionUnlock);
            SystemEvents.SessionSwitch += session;
            Guard(Tick);
            timer.Start();
            Dispatcher.Run();
            timer.Stop();
            SystemEvents.SessionSwitch -= session;
            Clear();
        }

        private void Guard(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                // Geçici bir hata (Explorer kapanıp açılırken olabilir) seçimi silmez; biraz sonra yeniden denenir.
                Logger.Error("Hareketli duvar kâğıdı", ex);
                Clear();
                _retryAt = DateTime.UtcNow.AddSeconds(5);
            }
        }

        /// <summary>Saniyede dört kez: ekranlar ya da Explorer değiştiyse yeniden bağlanır, gerekiyorsa duraklatır.</summary>
        private void Tick()
        {
            if (_closed || DateTime.UtcNow < _retryAt) return;
            var screens = Forms.Screen.AllScreens;
            if (_surfaces.Count != screens.Length || _surfaces.Any(s => !s.Alive) || _surfaces.Zip(screens).Any(p => p.First.Bounds != p.Second.Bounds))
            {
                Clear();
                if (Desktop() is not { } desktop) return; // Explorer yeniden başlıyor olabilir.
                foreach (var screen in screens) _surfaces.Add(new Surface(desktop.Parent, desktop.After, screen, _wallpaper, _failed));
            }

            var front = GetForegroundWindow();
            var covered = _settings.WallpaperPauseCovered && front != IntPtr.Zero && (IsZoomed(front) || FullscreenDetector.IsFullscreenAppActive())
                ? Forms.Screen.FromHandle(front).DeviceName
                : null;
            var battery = _settings.WallpaperPauseBattery && Forms.SystemInformation.PowerStatus.PowerLineStatus == Forms.PowerLineStatus.Offline;
            foreach (var surface in _surfaces)
                surface.Update(_locked || battery || covered == surface.Device, _settings.WallpaperMuted, _settings.WallpaperFit);
        }

        public void Refresh() => _dispatcher?.BeginInvoke(() => Guard(Tick));

        private void Clear()
        {
            foreach (var surface in _surfaces) surface.Dispose();
            _surfaces.Clear();
        }

        public void Dispose()
        {
            _closed = true;
            _dispatcher?.BeginInvokeShutdown(DispatcherPriority.Send);
            _thread.Join(TimeSpan.FromSeconds(3));
        }

        /// <summary>Simgelerin arkasında, durağan duvar kâğıdının önünde kalan yer.</summary>
        private static (IntPtr Parent, IntPtr After)? Desktop()
        {
            var progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero) return null;
            // Explorer'dan duvar kâğıdı katmanını (WorkerW) ayırmasını ister.
            SendMessageTimeout(progman, 0x052C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out _);

            // Windows 11 24H2 ve sonrası: simgeler ve WorkerW doğrudan Progman'ın içinde.
            var icons = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (icons != IntPtr.Zero) return (progman, icons);

            // Eski düzen: simgeleri taşıyan WorkerW'nin arkasındaki WorkerW.
            var worker = IntPtr.Zero;
            EnumWindows((window, _) =>
            {
                if (FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    worker = FindWindowEx(IntPtr.Zero, window, "WorkerW", null);
                return true;
            }, IntPtr.Zero);
            return worker == IntPtr.Zero ? null : (worker, IntPtr.Zero);
        }
    }

    /// <summary>Tek ekranı kaplayan oynatıcı.</summary>
    private sealed class Surface : IDisposable
    {
        private const string Origin = "https://wallpaper.example/";
        private const string Player = "https://player.example/";
        private readonly IntPtr _window;
        private readonly Action<string> _failed;
        private HwndSource? _source;
        private MediaElement? _video;
        private CoreWebView2Controller? _web;
        private bool _disposed;
        private readonly WallpaperKind _kind;
        private bool _paused, _muted = true, _fit, _loaded;
        private Task _pausing = Task.CompletedTask;
        private DateTime? _brokenAt;
        private static int _crashes;

        public string Device { get; }
        public Drawing.Rectangle Bounds { get; }
        /// <summary>Pencere kaybolduysa ya da oynatıcı süreci çöktüyse yanlış; ekran yeniden kurulur.</summary>
        public bool Alive => IsWindow(_window) && !(DateTime.UtcNow - _brokenAt > TimeSpan.FromSeconds(3));

        public Surface(IntPtr parent, IntPtr after, Forms.Screen screen, WallpaperSource wallpaper, Action<string> failed)
        {
            Device = screen.DeviceName;
            Bounds = screen.Bounds;
            _failed = failed;
            _kind = wallpaper.Kind;

            const int child = 0x40000000, visible = 0x10000000, clipChildren = 0x02000000, layered = 0x80000, noActivate = 0x08000000, blackRect = 0x4;
            var origin = new Point32 { X = Bounds.X, Y = Bounds.Y };
            MapWindowPoints(IntPtr.Zero, parent, ref origin, 1);
            // Progman'ın içinde yalnızca katmanlı alt pencere çizilir. WPF kendi penceresinden bu biçimi sildiği için
            // katmanlı bir taşıyıcı açılır, oynatıcı onun içine konur.
            _window = CreateWindowEx(layered | noActivate, "STATIC", "DeskWidgets duvar kâğıdı", child | visible | clipChildren | blackRect,
                origin.X, origin.Y, Bounds.Width, Bounds.Height, parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (_window == IntPtr.Zero) throw new InvalidOperationException($"Masaüstüne bağlanılamadı ({Marshal.GetLastWin32Error()}).");
            SetLayeredWindowAttributes(_window, 0, 255, 2);
            SetWindowPos(_window, after, origin.X, origin.Y, Bounds.Width, Bounds.Height, 0x0010 | 0x0040);

            if (wallpaper.Kind == WallpaperKind.Legacy) PlayLegacy(wallpaper);
            else _ = LoadWebAsync(wallpaper);
        }

        private void PlayLegacy(WallpaperSource wallpaper)
        {
            const int child = 0x40000000, visible = 0x10000000;
            _source = new HwndSource(new HwndSourceParameters("DeskWidgets oynatıcı")
            {
                ParentWindow = _window, WindowStyle = child | visible, PositionX = 0, PositionY = 0, Width = Bounds.Width, Height = Bounds.Height,
            });
            _video = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, IsMuted = true, ScrubbingEnabled = true };
            _video.MediaEnded += (_, _) =>
            {
                _video.Position = TimeSpan.Zero;
                _video.Play();
            };
            _video.MediaFailed += (_, e) =>
            {
                Logger.Error("Video duvar kâğıdı açılamadı", e.ErrorException);
                _failed("Windows bu videonun biçimini açamadı. mp4 ya da webm dene.");
            };
            _video.Source = new Uri(wallpaper.File);
            var root = new Grid { Background = Brushes.Black };
            root.Children.Add(_video);
            _source.RootVisual = root;
            _video.Play();
        }

        private async Task LoadWebAsync(WallpaperSource wallpaper)
        {
            try
            {
                var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskWidgets", "webview");
                CoreWebView2Environment environment;
                CoreWebView2Controller controller;
                // Uygulama ya da duvar kâğıdı hemen yeniden başlatılınca önceki süreçler klasörü bir süre bırakmaz.
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        environment = await CoreWebView2Environment.CreateAsync(null, data,
                            new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required"));
                        if (_disposed) return;
                        controller = await environment.CreateCoreWebView2ControllerAsync(_window);
                        break;
                    }
                    catch (COMException) when (attempt < 8)
                    {
                        await Task.Delay(1500);
                        if (_disposed) return;
                    }
                }
                if (_disposed)
                {
                    controller.Close();
                    return;
                }
                controller.ShouldDetectMonitorScaleChanges = false;
                controller.RasterizationScale = 1;
                controller.Bounds = new Drawing.Rectangle(0, 0, Bounds.Width, Bounds.Height);
                controller.DefaultBackgroundColor = Drawing.Color.Black;

                // Web duvar kâğıtları başkalarının yazdığı sayfalardır: pencere açamaz, indiremez, izin alamaz,
                // bilgisayarda yalnızca kendi klasörünü görür.
                var core = controller.CoreWebView2;
                var options = core.Settings;
                options.AreDefaultContextMenusEnabled = options.AreDevToolsEnabled = options.IsZoomControlEnabled = false;
                options.IsStatusBarEnabled = options.AreBrowserAcceleratorKeysEnabled = options.AreHostObjectsAllowed = false;
                options.IsGeneralAutofillEnabled = options.IsPasswordAutosaveEnabled = options.AreDefaultScriptDialogsEnabled = false;
                core.NewWindowRequested += (_, e) => e.Handled = true;
                core.DownloadStarting += (_, e) => e.Cancel = true;
                core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
                core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase) && e.Uri != Player;
                core.ProcessFailed += (_, e) =>
                {
                    Logger.Error($"Duvar kâğıdı oynatıcısı durdu: {e.ProcessFailedKind}");
                    // Ekran kartı ve yardımcı süreçleri kendiliğinden döner; bu ikisinde oynatıcı yeniden kurulmalı.
                    // Sürekli çöken bir sayfa sonsuza dek yeniden açılmaz.
                    if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited && _crashes++ < 5)
                        _brokenAt = DateTime.UtcNow;
                    // Tarayıcı süreci gidince denetim de ölür; yeniden kurulana dek ona dokunulmaz.
                    if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) _web = null;
                };
                var folder = Path.GetDirectoryName(wallpaper.File)!;
                core.SetVirtualHostNameToFolderMapping("wallpaper.example", folder, CoreWebView2HostResourceAccessKind.Allow);
                var address = Origin + Uri.EscapeDataString(Path.GetFileName(wallpaper.File));
                if (wallpaper.Kind == WallpaperKind.Web)
                {
                    // Wallpaper Engine'e özel işlevler yoksa sayfa hata verip boş kalmasın.
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(
                        "for (const n of ['wallpaperRegisterAudioListener','wallpaperRegisterMediaStatusListener','wallpaperRegisterMediaPropertiesListener'," +
                        "'wallpaperRegisterMediaThumbnailListener','wallpaperRegisterMediaPlaybackListener','wallpaperRegisterMediaTimelineListener'," +
                        "'wallpaperRequestRandomFileForProperty']) window[n] = window[n] || (() => {});");
                    await core.AddScriptToExecuteOnDocumentCreatedAsync(WebPauseScript);
                    core.NavigationCompleted += async (_, _) => await core.ExecuteScriptAsync(
                        $"window.wallpaperPropertyListener?.applyUserProperties?.({wallpaper.Properties ?? "{}"}); window.wallpaperPropertyListener?.applyGeneralProperties?.({{fps: 30}});");
                    core.Navigate(address);
                }
                else
                {
                    core.WebMessageReceived += (_, _) => _failed("Bu dosyanın biçimi oynatılamadı.");
                    core.NavigationCompleted += async (_, _) => await ApplyFitAsync();
                    var video = Path.GetExtension(wallpaper.File).ToLowerInvariant() is ".mp4" or ".m4v" or ".mov" or ".mkv" or ".webm" or ".ogv";
                    var error = "onerror=\"chrome.webview.postMessage('error')\"";
                    var element = video ? $"<video src=\"{address}\" autoplay loop muted playsinline {error} onloadeddata=\"if(!this.videoWidth)chrome.webview.postMessage('error');this.muted=false\"></video><script>{VideoPauseScript}</script>"
                        : $"<img src=\"{address}\" {error}><script>{ImageScript}</script>";
                    // Kare çözücü yalnızca güvenli (https) sayfada çalışır; sayfa diske yazılmadan buradan sunulur.
                    var page = Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><style>html,body{margin:0;height:100%;overflow:hidden;background:#000}" +
                                          "video,img,canvas{width:100%;height:100%;object-fit:cover}</style>" + element);
                    core.AddWebResourceRequestedFilter(Player, CoreWebView2WebResourceContext.All);
                    core.WebResourceRequested += (_, e) => e.Response = environment.CreateWebResourceResponse(
                        new MemoryStream(page), 200, "OK", "Content-Type: text/html; charset=utf-8");
                    core.Navigate(Player);
                }
                _web = controller;
                core.IsMuted = _muted || _paused;
                core.NavigationCompleted += async (_, _) =>
                {
                    // Kapalıyken açıldıysa da ilk kare çizilsin; yoksa pilde masaüstü siyah kalır.
                    await Task.Delay(1500);
                    _loaded = true;
                    if (_paused) Pause();
                };
            }
            catch (Exception ex)
            {
                Logger.Error("Duvar kâğıdı oynatıcısı açılamadı", ex);
                // Seçim silinmez: sorun dosyada değil, bir sonraki açılışta çalışabilir.
                if (!_disposed)
                    Application.Current?.Dispatcher.BeginInvoke(() => ToastWindow.Show("Duvar kâğıdı açılamadı", "Oynatıcı açılamadı (Microsoft Edge WebView2 gerekli)."));
            }
        }

        private Task ApplyFitAsync() => _web?.CoreWebView2.ExecuteScriptAsync(
            $"document.querySelectorAll('video,img,canvas').forEach(e => e.style.objectFit = '{(_fit ? "contain" : "cover")}')") ?? Task.CompletedTask;

        public void Update(bool pause, bool muted, bool fit)
        {
            var refit = fit != _fit;
            (_muted, _fit) = (muted, fit);
            if (_video is not null)
            {
                _video.IsMuted = muted;
                _video.Stretch = fit ? Stretch.Uniform : Stretch.UniformToFill;
            }
            else if (_web is not null)
            {
                _web.CoreWebView2.IsMuted = muted || pause;
                if (refit) _ = ApplyFitAsync();
            }
            if (pause == _paused) return;
            _paused = pause;
            if (pause) _video?.Pause();
            else _video?.Play();
            if (_loaded) Pause();
        }

        /// <summary>
        /// Oynatıcı gizlenmez ve askıya alınmaz (gizlenince arkası boş kalır, her zaman geri uyanmaz): sayfa son
        /// karede kendisi durur. İstekler sırayla işlenir, hızlı pencere geçişlerinde biri ötekinin önüne geçemez.
        /// </summary>
        private void Pause() => _pausing = PauseAsync(_pausing, _paused);

        private async Task PauseAsync(Task previous, bool pause)
        {
            await previous;
            if (_disposed || _web is null) return;
            try
            {
                var state = pause ? "true" : "false";
                await _web.CoreWebView2.ExecuteScriptAsync($"window.__dwPause?.({state}); window.wallpaperPropertyListener?.setPaused?.({state});");
            }
            catch (Exception ex)
            {
                if (!_disposed) Logger.Error("Duvar kâğıdı duraklatılamadı", ex);
            }
        }

        private const string VideoPauseScript =
            "window.__dwPause = p => { const v = document.querySelector('video'); if (p) v.pause(); else v.play().catch(() => {}); };";

        // Hareketli resim (GIF, WebP…) <img> ile durdurulamaz; kareleri tuvale kendimiz çizeriz. Çizilemezse <img> oynar.
        private const string ImageScript = """
            let paused = false;
            window.__dwPause = p => paused = p;
            (async () => {
              const img = document.querySelector('img'), wait = ms => new Promise(r => setTimeout(r, ms));
              const reply = await fetch(img.src);
              const decoder = new ImageDecoder({ data: await reply.arrayBuffer(), type: reply.headers.get('content-type') });
              await decoder.completed;
              await decoder.tracks.ready;
              const count = decoder.tracks.selectedTrack.frameCount;
              if (count < 2) return;
              const canvas = document.createElement('canvas'), pen = canvas.getContext('2d');
              for (let i = 0; ; ) {
                if (paused && !img.isConnected) { await wait(100); continue; }
                const { image } = await decoder.decode({ frameIndex: i });
                if (canvas.width !== image.displayWidth) { canvas.width = image.displayWidth; canvas.height = image.displayHeight; }
                pen.clearRect(0, 0, canvas.width, canvas.height);
                pen.drawImage(image, 0, 0);
                const delay = (image.duration || 100000) / 1000;
                image.close();
                if (img.isConnected) { canvas.style.objectFit = img.style.objectFit; img.replaceWith(canvas); }
                await wait(delay < 20 ? 100 : delay);
                i = (i + 1) % count;
              }
            })();
            """;

        private const string WebPauseScript = """
            (() => {
              const frame = window.requestAnimationFrame.bind(window);
              let paused = false, waiting = [];
              const run = callback => frame(time => paused ? waiting.push(callback) : callback(time));
              window.requestAnimationFrame = run;
              window.__dwPause = p => {
                if (p === paused) return;
                paused = p;
                document.querySelectorAll('video,audio').forEach(m => p ? m.pause() : m.play().catch(() => {}));
                document.getAnimations().forEach(a => p ? a.pause() : a.play());
                if (!p) waiting.splice(0).forEach(run);
              };
            })();
            """;

        public void Dispose()
        {
            _disposed = true;
            _video?.Close();
            _source?.Dispose();
            _web?.Close();
            DestroyWindow(_window);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point32
    {
        public int X, Y;
    }

    private delegate bool EnumProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SystemParametersInfo(int action, int parameter, StringBuilder value, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr wParam, IntPtr lParam, int flags, int timeout, out IntPtr result);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern int MapWindowPoints(IntPtr from, IntPtr to, ref Point32 point, int count);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, int key, byte alpha, int flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string title, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern int SetThreadDpiHostingBehavior(int behavior);
}

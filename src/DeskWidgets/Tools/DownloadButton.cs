using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Core;
using Windows.Media.Control;

namespace DeskWidgets.Tools;

/// <summary>
/// Eklentisiz indirme düğmesi: öndeki pencere bir tarayıcıysa adres çubuğunu okur; bir video sayfası açıksa ya da
/// tarayıcı bir şey oynatıyorsa pencerenin sağ üstünde yüzen "İndir" düğmesi gösterir. Adres kaydedilmez ve
/// kullanıcı düğmeye basmadıkça hiçbir yere gönderilmez.
/// </summary>
public sealed class DownloadButton : IDisposable
{
    private static readonly string[] Browsers = { "chrome", "opera", "msedge", "brave", "vivaldi", "firefox" };

    private readonly WidgetManager _manager;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(800) };
    private Overlay? _overlay;
    private bool _busy;
    private string _dismissed = "";

    // Yalnızca arka plan okumasında kullanılır (_busy iki okumanın çakışmasını engeller).
    private IntPtr _cachedWindow;
    private AutomationElement? _cachedBar;
    private GlobalSystemMediaTransportControlsSessionManager? _media;

    private sealed record Found(string Url, double BarBottom, Rect32 Window);

    public DownloadButton(WidgetManager manager)
    {
        _manager = manager;
        _timer.Tick += async (_, _) => await TickAsync();
        _timer.Start();
    }

    private async Task TickAsync()
    {
        if (_busy) return;
        if (!_manager.Settings.DownloadButton || FullscreenDetector.IsFullscreenAppActive())
        {
            _overlay?.Hide();
            return;
        }
        var window = GetForegroundWindow();
        GetWindowThreadProcessId(window, out var process);

        _busy = true;
        try
        {
            var found = await Task.Run(() => ReadAsync(window, (int)process));
            if (found is null || found.Url == _dismissed) _overlay?.Hide();
            else Show(found);
        }
        catch (Exception ex)
        {
            // Pencere okunurken kapanabilir.
            if (ex is not ElementNotAvailableException) Logger.Error("İndirme düğmesi", ex);
            _cachedBar = null;
            _overlay?.Hide();
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task<Found?> ReadAsync(IntPtr window, int process)
    {
        string name;
        try
        {
            using var owner = System.Diagnostics.Process.GetProcessById(process);
            name = owner.ProcessName.ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return null;
        }
        if (!Browsers.Contains(name) || !GetWindowRect(window, out var rect) || IsIconic(window)) return null;

        if (window != _cachedWindow || _cachedBar is null)
        {
            _cachedWindow = window;
            // Araç çubuğu ağaçta sayfadan önce gelir; ilk metin kutusu adres çubuğudur.
            _cachedBar = AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
        }
        if (_cachedBar is not { } bar) return null;
        var bounds = bar.Current.BoundingRectangle;
        // Pencerenin üst kısmında değilse sayfadaki bir kutudur, adres çubuğu değil.
        if (bounds.IsEmpty || bounds.Top - rect.Top > 200)
        {
            _cachedBar = null;
            return null;
        }
        if (bar.Current.HasKeyboardFocus) return null; // Adres yazılırken gösterme.
        if (!bar.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)) return null;
        if (VideoLinks.Address(((ValuePattern)pattern).Current.Value) is not { } url || VideoLinks.IsProtected(url)) return null;
        if (VideoLinks.IsIncompleteVideoAddress(url)) return null;

        if (!VideoLinks.IsVideoPage(url) && !await IsPlayingAsync(name)) return null;
        return new Found(url, bounds.Bottom, rect);
    }

    private async Task<bool> IsPlayingAsync(string browser)
    {
        _media ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var key = browser == "msedge" ? "edge" : browser;
        return _media.GetSessions().Any(s => s.SourceAppUserModelId.Contains(key, StringComparison.OrdinalIgnoreCase)
            && s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
    }

    private void Show(Found found)
    {
        _overlay ??= new Overlay(Download, () => _dismissed = _overlay!.Url, () => _manager.Settings.DownloadSubtitles, value =>
        {
            _manager.Settings.DownloadSubtitles = value;
            _manager.Save();
        });
        if (_overlay.Url != found.Url) _overlay.Collapse();
        _overlay.Url = found.Url;
        if (!_overlay.IsVisible) _overlay.Show();
        var scale = VisualTreeHelper.GetDpi(_overlay).DpiScaleX;
        _overlay.UpdateLayout();
        _overlay.Left = found.Window.Right / scale - _overlay.ActualWidth - 28;
        _overlay.Top = found.BarBottom / scale + 52;
    }

    private void Download(string url, DownloadFormat format)
    {
        if (!Downloader.ToolsReady)
        {
            DownloadWindow.Open(_manager, url);
            return;
        }
        var folder = _manager.Settings.DownloadFolder is { Length: > 0 } chosen ? chosen
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        DownloadWindow.Open(_manager, url);
        _ = Downloader.StartAsync(new DownloadJob { Url = url, Format = format, Folder = folder, Title = url, Subtitles = _manager.Settings.DownloadSubtitles });
    }

    public void Dispose()
    {
        _timer.Stop();
        _overlay?.Close();
    }

    /// <summary>Tarayıcıdan odağı almayan küçük yüzen pencere.</summary>
    private sealed class Overlay : Window
    {
        private readonly StackPanel _menu = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        public string Url { get; set; } = "";

        public Overlay(Action<string, DownloadFormat> download, Action dismiss, Func<bool> getSubtitles, Action<bool> setSubtitles)
        {
            Title = L.T("DeskWidgets İndir");
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;

            Button Add(Panel to, string text, Action click)
            {
                var button = new Button { Content = text, Style = (Style)Application.Current.FindResource("RowButton"), Margin = new Thickness(2), FontSize = 13 };
                button.Click += (_, _) => click();
                to.Children.Add(button);
                return button;
            }
            void Start(DownloadFormat format)
            {
                Collapse();
                download(Url, format);
            }

            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var main = Add(bar, "⭳  İndir", () => Start(DownloadFormat.P1080));
            main.FontWeight = FontWeights.SemiBold;
            main.SetResourceReference(BackgroundProperty, "Accent");
            Add(bar, "▾", () => _menu.Visibility = _menu.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible).ToolTip = L.T("Kalite seç");
            Add(bar, "✕", () =>
            {
                dismiss();
                Hide();
            }).ToolTip = L.T("Bu sayfada gizle");
            Add(_menu, "En iyi kalite", () => Start(DownloadFormat.Best));
            Add(_menu, "4K (2160p)", () => Start(DownloadFormat.P2160));
            Add(_menu, "1440p", () => Start(DownloadFormat.P1440));
            Add(_menu, "1080p", () => Start(DownloadFormat.P1080));
            Add(_menu, "720p", () => Start(DownloadFormat.P720));
            Add(_menu, "480p", () => Start(DownloadFormat.P480));
            Add(_menu, "Yalnızca ses (MP3)", () => Start(DownloadFormat.Mp3));
            Add(_menu, "Yalnızca ses (M4A)", () => Start(DownloadFormat.M4a));
            var subtitle = new CheckBox { Content = L.T("Altyazı (TR/EN)"), Foreground = Brushes.White, Margin = new Thickness(8, 6, 8, 4), Focusable = false };
            subtitle.Click += (_, _) => setSubtitles(subtitle.IsChecked == true);
            _menu.Children.Add(subtitle);
            IsVisibleChanged += (_, _) => subtitle.IsChecked = getSubtitles();

            var panel = new StackPanel();
            panel.Children.Add(bar);
            panel.Children.Add(_menu);
            Content = new Border
            {
                Child = panel, Padding = new Thickness(4), CornerRadius = new CornerRadius(10),
                Background = ThemeService.Brush("#F21C1C22"), BorderBrush = ThemeService.Brush("#40FFFFFF"), BorderThickness = new Thickness(1),
            };
            SourceInitialized += (_, _) =>
            {
                var handle = new WindowInteropHelper(this).Handle;
                const int exStyle = -20, noActivate = 0x08000000, toolWindow = 0x80;
                SetWindowLong(handle, exStyle, GetWindowLong(handle, exStyle) | noActivate | toolWindow);
            };
        }

        public void Collapse() => _menu.Visibility = Visibility.Collapsed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect32 rect);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
}

/// <summary>Adres çubuğundaki yazıyı bağlantıya çevirir ve video sayfalarını tanır.</summary>
public static class VideoLinks
{
    private static readonly Regex Video = new(
        @"^https?://([\w-]+\.)*(youtube\.com/(watch\?|shorts/|live/)|youtu\.be/[\w-]+|instagram\.com/([\w.]+/)?(reel|reels|p|tv)/|" +
        @"tiktok\.com/@[\w.]+/video/|(twitter|x)\.com/\w+/status/|vimeo\.com/\d+|dailymotion\.com/video/|facebook\.com/(watch|reel/|[\w.]+/videos/)|" +
        @"reddit\.com/r/\w+/comments/|twitch\.tv/(videos/\d+|\w+/clip/)|soundcloud\.com/[\w-]+/[\w-]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Protected = new(@"^https?://([\w-]+\.)*(netflix\.com|disneyplus\.com|primevideo\.com|open\.spotify\.com|hbomax\.com|max\.com)(/|$)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsVideoPage(string url) => Video.IsMatch(url);

    public static bool IsProtected(string url) => Protected.IsMatch(url);

    /// <summary>YouTube home/feed/playlist URLs are not a single selected video.</summary>
    public static bool IsIncompleteVideoAddress(string text)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return false;
        var host = uri.Host;
        bool youtube = host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase) ||
            host.Equals("youtube-nocookie.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".youtube-nocookie.com", StringComparison.OrdinalIgnoreCase);
        bool shortened = host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".youtu.be", StringComparison.OrdinalIgnoreCase);
        if (!youtube && !shortened) return false;
        if (shortened) return !Regex.IsMatch(uri.AbsolutePath, @"^/[\w-]+/?$");
        if (Regex.IsMatch(uri.AbsolutePath, @"^/(shorts|live|embed|v)/[\w-]+/?$", RegexOptions.IgnoreCase))
            return uri.AbsolutePath.Contains("/videoseries", StringComparison.OrdinalIgnoreCase);
        if (uri.AbsolutePath != "/watch") return true;
        return !uri.Query.TrimStart('?').Split('&').Any(part => part.StartsWith("v=", StringComparison.Ordinal) && Regex.IsMatch(part[2..], @"^[\w-]+$"));
    }

    /// <summary>Tarayıcılar "https://" kısmını göstermez; arama sözü ya da iç sayfaysa null.</summary>
    public static string? Address(string? text)
    {
        var value = text?.Trim() ?? "";
        if (value.Length == 0 || value.Contains(' ')) return null;
        if (!value.Contains("://", StringComparison.Ordinal)) value = "https://" + value;
        return Downloader.IsWebUrl(value) ? value : null;
    }
}

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.NowPlaying;
using DeskWidgets.Widgets.SystemMonitor;
using DeskWidgets.Widgets.Weather;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

/// <summary>macOS tarzı üst çubuk: menü, açık uygulama, çalan şarkı, sistem durumu ve saat.</summary>
public sealed class TopBarWindow : Window
{
    private const double BarHeight = 32;

    /// <summary>Panelden açılıp kapatılabilen öğeler.</summary>
    public static readonly (string Key, string Name, string Description)[] Items =
    {
        ("title", "Pencere başlığı", "Uygulama adının yanındaki başlık."),
        ("media", "Çalan şarkı", "Şarkı adı ve oynatma düğmeleri."),
        ("reminder", "Sıradaki hatırlatıcı", "Kalan süre; yalnızca hatırlatıcı varken."),
        ("weather", "Hava durumu", "Hava widget'ındaki şehir."),
        ("load", "CPU / RAM", "İşlemci ve bellek kullanımı."),
        ("screen", "Ekran süresi", "Bugün ekran başında geçen süre; tıklayınca ayrıntılar."),
        ("claude", "Claude Code kullanımı", "Hesap limitleri ve sıfırlanma saatleri."),
        ("codex", "Codex kullanımı", "ChatGPT hesabının Codex limitleri ve sıfırlanma saatleri."),
        ("volume", "Ses", "Ses düzeyi; tekerlekle ayarlanır."),
        ("battery", "Pil", "Pil yüzdesi."),
        ("download", "İndirici düğmesi", "Video ya da ses indirme penceresini açar."),
        ("tools", "Araç düğmeleri", "Ekran görüntüsü, yazı kopyalama, sabitleme, uyanık tutma."),
    };
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    private readonly WidgetManager _manager;
    private readonly AssistantService _assistant;
    private readonly Action _showCommands;
    private readonly ActiveWindow _active = new();
    private readonly MediaService _media = new();
    private readonly SystemStats _stats = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private AppBar? _appBar;
    private int _ticks;
    private readonly Dictionary<string, FrameworkElement> _items = new();
    private DateTime _weatherAt;
    private (string City, GeoLocation Location)? _place;
    private Popup? _openPopup;

    private readonly TextBlock _app = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
    private readonly TextBlock _title = new() { MaxWidth = 320, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _song = new() { MaxWidth = 230, TextTrimming = TextTrimming.CharacterEllipsis };
    // DockPanel: yer daraldığında şarkı adı kısalır (StackPanel sınırsız genişlik verip sağdaki düğmelere binerdi).
    private readonly DockPanel _mediaPanel = new() { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _claude = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 };
    private readonly TextBlock _screen = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 };
    private readonly TextBlock _codex = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 };
    private readonly TextBlock _load = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 };
    private readonly TextBlock _battery = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
    private readonly Button _play;
    private readonly Button _awake;
    private readonly Button _weather;
    private readonly Button _reminder;
    private readonly Button _volume;
    private readonly Button _clock;

    /// <summary>Çubuk yerleşince alt kenarını bildirir.</summary>
    public event Action<double>? Placed;

    public TopBarWindow(WidgetManager manager, AssistantService assistant, Action showCommands)
    {
        _manager = manager;
        _assistant = assistant;
        _showCommands = showCommands;

        Title = "DeskWidgets üst çubuk";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Height = BarHeight;
        Width = SystemParameters.PrimaryScreenWidth;
        Left = 0;
        Top = 0;
        Foreground = ThemeService.Ink;
        FontSize = 12.5;
        SetResourceReference(FontFamilyProperty, "UiFont");
        SetResourceReference(BackgroundProperty, "BarBackground");

        // Sol: menü, açık uygulama, pencere başlığı.
        var left = new DockPanel { Margin = new Thickness(6, 0, 0, 0) };
        var menu = BarButton(Glyph(""), "DeskWidgets menüsü", null);
        menu.Click += (_, _) => ShowMenu(menu);
        DockPanel.SetDock(menu, Dock.Left);
        _app.Margin = new Thickness(0);
        var app = BarButton(_app, "Pencereyi yerleştir", null);
        app.Click += (_, _) => ShowWindowMenu(app);
        app.Margin = new Thickness(2, 2, 6, 2);
        DockPanel.SetDock(app, Dock.Left);
        left.Children.Add(menu);
        _spots["menu"] = menu;
        left.Children.Add(app);
        left.Children.Add(Item("title", _title));

        // Orta: çalan şarkı.
        _play = BarButton(Glyph(""), "Oynat / duraklat", () => _ = _media.TogglePlayPauseAsync());
        _mediaPanel.Children.Add(BarButton(Glyph(""), "Önceki", () => _ = _media.PreviousAsync()));
        _mediaPanel.Children.Add(_play);
        _mediaPanel.Children.Add(BarButton(Glyph(""), "Sonraki", () => _ = _media.NextAsync()));
        _song.VerticalAlignment = VerticalAlignment.Center;
        _song.Margin = new Thickness(6, 0, 0, 0);
        _mediaPanel.Children.Add(_song);
        foreach (UIElement child in _mediaPanel.Children)
            if (child != _song) DockPanel.SetDock(child, Dock.Left); // Şarkı adı son çocuk: kalan yeri doldurur, sığmazsa "…" ile kısalır.

        // Sağ: araçlar, sistem, ses, pil, saat.
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 6, 0) };
        _reminder = BarButton("", "Sıradaki hatırlatıcı", null);
        _reminder.Click += (_, _) => ShowCalendar(_reminder);
        right.Children.Add(Item("reminder", _reminder));
        _weather = BarButton("", "Hava durumu", null);
        _weather.Visibility = Visibility.Collapsed;
        right.Children.Add(Item("weather", _weather));
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(Item("tools", tools));
        var island = BarButton(Glyph("\uE71D"), null, () => IslandWindow.Toggle());
        var command = BarButton(Glyph("\uE721"), null, showCommands);
        right.Children.Add(island);
        right.Children.Add(command);
        var download = BarButton(Glyph("\uE896"), "İndirici: video ya da ses indir", () => DownloadWindow.Open(_manager));
        right.Children.Add(Item("download", download));
        _spots["download"] = download;
        _spots["panel"] = island;
        _spots["command"] = command;
        var center = BarButton(Glyph("\uE9E9"), "Denetim merkezi", null);
        center.Click += (_, _) => ShowControlCenter(center);
        right.Children.Add(center);
        _spots["control"] = center;
        var capture = BarButton(Glyph("\uE722"), null, () => _ = ScreenTools.CaptureAsync());
        tools.Children.Add(capture);
        var ocr = BarButton(Glyph("\uE8D2"), null, () => _ = ScreenTools.ReadTextAsync());
        tools.Children.Add(ocr);
        var pin = BarButton(Glyph("\uE718"), null, PinLast);
        tools.Children.Add(pin);

        // Kullanıcı kısayolu değiştirince ipuçları da değişir.
        _shortcutTips = () =>
        {
            island.ToolTip = "Üst panel: müzik, takvim, pano, raf…" + Shortcuts.Suffix(Shortcuts.Panel);
            command.ToolTip = "Komut kutusu" + Shortcuts.Suffix(Shortcuts.Command);
            capture.ToolTip = "Ekran görüntüsü" + Shortcuts.Suffix(Shortcuts.Capture);
            ocr.ToolTip = "Ekrandaki yazıyı kopyala" + Shortcuts.Suffix(Shortcuts.Ocr);
            pin.ToolTip = "Son pencereyi üstte sabitle / bırak" + Shortcuts.Suffix(Shortcuts.Pin);
        };
        _shortcutTips();
        Shortcuts.Changed += _shortcutTips;
        _awake = BarButton(Glyph(""), "Uyanık tut", () =>
        {
            _assistant.SetKeepAwake(!_assistant.KeepAwake);
            UpdateAwake();
        });
        tools.Children.Add(_awake);
        right.Children.Add(Item("load", BarButton(_load, "İşlemci ve bellek  ·  tıkla: çalışan programları göster", () => IslandWindow.Toggle("processes"))));
        right.Children.Add(Item("screen", BarButton(_screen, "Bugünkü ekran süresi  ·  tıkla: ayrıntıları göster", () =>
        {
            ProcessView.OpenOnScreenTime = true;
            IslandWindow.Toggle("processes");
        })));
        right.Children.Add(Item("claude", BarButton(_claude, null, null)));
        right.Children.Add(Item("codex", BarButton(_codex, null, null)));
        UsageService.Changed += UpdateUsage;
        UpdateUsage();
        _volume = BarButton(Glyph(""), "Ses  ·  tıkla: sustur, tekerlek: ayarla", () =>
        {
            VolumeService.ToggleMute("");
            UpdateVolume();
        });
        _volume.MouseWheel += (_, e) =>
        {
            if (VolumeService.Get("") is not { } state) return;
            VolumeService.SetLevel("", state.Level + Math.Sign(e.Delta) * 0.04);
            UpdateVolume();
        };
        right.Children.Add(Item("volume", _volume));
        right.Children.Add(Item("battery", _battery));
        _clock = BarButton("", "Takvim ve hatırlatıcılar", null);
        _clock.Click += (_, _) => ShowCalendar(_clock);
        right.Children.Add(_clock);
        _spots["clock"] = _clock;

        var grid = new Grid();
        // Sol ve sağ kendi genişliğini alır; orta (müzik) kalan yere sığar, taşarsa kırpılır. Böylece hiçbir şey üst üste binmez.
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var media = Item("media", _mediaPanel);
        media.ClipToBounds = true;
        media.Margin = new Thickness(12, 0, 12, 0);
        Grid.SetColumn(media, 1);
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(media);
        grid.Children.Add(right);
        Content = grid;

        ApplyItems();
        _manager.Changed += ApplyItems;

        SourceInitialized += (_, _) => _appBar = new AppBar(this, BarHeight);
        Loaded += async (_, _) =>
        {
            Placed?.Invoke(_appBar!.Bottom);
            Tick();
            _timer.Start();
            _media.Changed += () => Dispatcher.BeginInvoke(UpdateMedia);
            try
            {
                await _media.InitAsync();
            }
            catch (Exception ex)
            {
                Logger.Error("Üst çubuk medya bilgisini alamadı", ex);
            }
        };
        _timer.Tick += (_, _) => Tick();
        // Ayrılan alan, pencere yok edilmeden önce geri verilmeli (Closed'da tutamaç artık geçersiz).
        Closing += (_, _) => _appBar?.Dispose();
        Closed += (_, _) =>
        {
            Shortcuts.Changed -= _shortcutTips;
            _timer.Stop();
            _manager.Changed -= ApplyItems;
            UsageService.Changed -= UpdateUsage;
            _media.Dispose();
        };
    }

    private void Tick()
    {
        // Tam ekran oyun/video varken çubuk çekilsin.
        bool fullscreen = FullscreenDetector.IsFullscreenAppActive(primaryOnly: true);
        var visibility = fullscreen ? Visibility.Hidden : Visibility.Visible;
        if (Visibility != visibility) Visibility = visibility;
        if (fullscreen) return;

        var info = _active.Read();
        _app.Text = info?.App ?? "Masaüstü";
        _title.Text = info?.Title ?? "";
        _clock.Content = DateTime.Now.ToString("d MMM ddd   HH:mm", Tr);
        UpdateReminder();

        if (_ticks++ % 4 != 0) return; // Aşağıdakiler 2 saniyede bir yeter.

        var cpu = _stats.ReadCpu();
        var memory = SystemStats.ReadMemory();
        int screenSeconds = ScreenTime.Shared.Day(DateTime.Now).Active;
        _screen.Text = "Ekran " + (screenSeconds < 60 ? "0d" : ScreenTime.Format(screenSeconds / 60 * 60));
        _load.Text = $"CPU %{cpu ?? 0:F0}  RAM %{(memory is { } m ? 100.0 * m.Used / m.Total : 0):F0}";
        if (DateTime.Now >= _weatherAt) _ = UpdateWeatherAsync();
        UpdateVolume();
        UpdateBattery();
        UpdateAwake();
        UpdateUsage();
    }

    private readonly Dictionary<string, FrameworkElement> _spots = new();
    private Action? _shortcutTips;

    /// <summary>Turda gösterilecek öğenin ekrandaki yeri (DIP); gizli ya da boşsa null.</summary>
    public Rect? Locate(string key)
    {
        var element = _spots.GetValueOrDefault(key) ?? _items.GetValueOrDefault(key);
        if (element is null || !element.IsVisible || element.ActualWidth < 6 || PresentationSource.FromVisual(element) is not { CompositionTarget: { } target }) return null;
        var topLeft = target.TransformFromDevice.Transform(element.PointToScreen(new Point(0, 0)));
        return new Rect(topLeft, new Size(element.ActualWidth, element.ActualHeight));
    }

    internal FrameworkElement? OnboardingElement(string key) =>
        _spots.GetValueOrDefault(key) ?? _items.GetValueOrDefault(key);

    /// <summary>Öğeyi, panelden gizlenebilsin diye bir kabın içine koyar.</summary>
    private Border Item(string key, UIElement element)
    {
        var holder = new Border { Child = element };
        _items[key] = holder;
        return holder;
    }

    private void ApplyItems()
    {
        foreach (var (key, element) in _items)
            element.Visibility = _manager.Settings.HiddenBarItems.Contains(key) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void PinLast()
    {
        if (_active.Last is { } last) WindowPinner.Toggle(last.Handle);
    }

    private void UpdateReminder()
    {
        var next = _manager.Settings.Reminders.OrderBy(r => r.When).FirstOrDefault();
        var now = DateTime.Now;
        // Takvim etkinliği (bağlıysa): sürüyor ya da 12 saat içinde başlıyor; hatırlatıcıdan önceyse o gösterilir.
        var ev = CalendarFeed.Next(now, TimeSpan.FromHours(12));
        if (ev is not null && (next is null || ev.Start <= next.When))
        {
            string title = ev.Title.Length > 22 ? ev.Title[..21] + "…" : ev.Title;
            var until = ev.Start - now;
            string when = until <= TimeSpan.Zero ? "şimdi" : until.TotalHours >= 1 ? $"{ev.Start:HH:mm}" : $"{Math.Ceiling(until.TotalMinutes):F0} dk";
            _reminder.Content = $"📅 {when} · {title}";
            _reminder.ToolTip = $"{ev.Title}\n{ev.Start:d MMM HH:mm}–{ev.End:HH:mm}" + (ev.JoinUrl is null ? "" : "\nKatılmak için takvimi aç.");
            _reminder.Visibility = Visibility.Visible;
            return;
        }
        _reminder.ToolTip = "Sıradaki hatırlatıcı";
        _reminder.Visibility = next is null ? Visibility.Collapsed : Visibility.Visible;
        if (next is null) return;
        var left = next.When - now;
        _reminder.Content = left.TotalHours >= 1 ? $"⏰ {next.When:HH:mm}"
            : left.TotalMinutes >= 1 ? $"⏰ {Math.Ceiling(left.TotalMinutes):F0} dk"
            : $"⏰ {Math.Max(0, left.Seconds)} sn";
    }

    /// <summary>Hava widget'ında seçili şehrin sıcaklığı; widget kapalı olsa da.</summary>
    private async Task UpdateWeatherAsync()
    {
        _weatherAt = DateTime.Now.AddMinutes(15);
        if (_manager.Settings.HiddenBarItems.Contains("weather"))
        {
            _weatherAt = DateTime.Now; // Açılınca hemen gelsin.
            return;
        }

        var config = _manager.Settings.Widgets.Concat(_manager.Settings.Removed).FirstOrDefault(w => w.Type == "weather");
        var city = config?.Settings.GetValueOrDefault("city") ?? "İstanbul";
        try
        {
            if (_place?.City != city)
            {
                if (await WeatherService.FindCityAsync(city) is not { } found) return;
                _place = (city, found);
            }
            var data = await WeatherService.GetForecastAsync(_place.Value.Location.Latitude, _place.Value.Location.Longitude);
            var (text, icon) = WeatherCodes.Describe(data.WeatherCode, data.IsDay);
            _weather.Content = $"{icon} {Math.Round(data.Temperature):F0}°";
            _weather.ToolTip = $"{_place.Value.Location.Name}: {text}, hissedilen {Math.Round(data.FeelsLike):F0}°";
            _weather.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Logger.Error("Üst çubuk hava durumunu alamadı", ex);
            _weatherAt = DateTime.Now.AddMinutes(2);
        }
    }

    private async void UpdateMedia()
    {
        var snapshot = await _media.GetSnapshotAsync();
        _mediaPanel.Visibility = snapshot is null ? Visibility.Collapsed : Visibility.Visible;
        if (snapshot is null) return;
        _song.Text = snapshot.Artist.Length > 0 ? $"{snapshot.Title} — {snapshot.Artist}" : snapshot.Title;
        _play.Content = Glyph(snapshot.IsPlaying ? "" : "");
    }

    private void UpdateVolume()
    {
        if (VolumeService.Get("") is not { } state) return;
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(Glyph(state.Muted ? "" : ""));
        content.Children.Add(new TextBlock { Text = $" %{state.Level * 100:F0}", VerticalAlignment = VerticalAlignment.Center });
        _volume.Content = content;
    }

    private void UpdateBattery()
    {
        var power = Forms.SystemInformation.PowerStatus;
        bool none = power.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery);
        _battery.Visibility = none ? Visibility.Collapsed : Visibility.Visible;
        var plug = power.PowerLineStatus == Forms.PowerLineStatus.Online ? " ⚡" : "";
        _battery.Text = $"Pil %{power.BatteryLifePercent * 100:F0}{plug}";
    }

    private void UpdateUsage()
    {
        var now = DateTime.Now;
        SetUsage(_claude, "Claude", UsageService.ClaudeAccountLimits, AccountUsage.Problem, now);
        SetUsage(_codex, "Codex", UsageService.CodexLimits,
            UsageService.CodexRefreshFailed ? "Sorgu başarısız. Codex CLI ve ChatGPT oturumunu kontrol et." : null, now);
    }

    private static void SetUsage(TextBlock label, string name, RateLimitSnapshot? limits, string? problem, DateTime now)
    {
        // Çubukta yalnızca yüzdeler (kısa); sıfırlanma saatleri üzerine gelince görünür.
        var windows = new List<string>();
        var details = new List<string>();
        if (limits?.Session is { } session && session.Resets > now)
        {
            windows.Add($"%{session.Percent:0}");
            details.Add($"5 saatlik oturum: %{session.Percent:0}, {FormatReset(session.Resets, now)} sıfırlanır");
        }
        if (limits?.Week is { } week && week.Resets > now)
        {
            windows.Add($"hafta %{week.Percent:0}");
            details.Add($"Haftalık: %{week.Percent:0}, {FormatReset(week.Resets, now)} sıfırlanır");
        }

        label.Text = windows.Count == 0 ? $"{name} –" :
            $"{name}{(problem is null ? "" : "*")} {string.Join(" · ", windows)}";
        string status = windows.Count == 0 ? "Güncel limit bekleniyor." :
            $"{string.Join("\n", details)}\nSon veri: {limits!.Updated.ToString("dd.MM HH:mm", Tr)}.";
        label.ToolTip = problem is null ? status : $"{status}\n{problem}";
    }

    private static string FormatReset(DateTime resets, DateTime now) =>
        resets.ToString(resets.Date == now.Date ? "HH:mm" : "d MMM ddd HH:mm", Tr);

    private void UpdateAwake()
    {
        if (_assistant.KeepAwake) _awake.SetResourceReference(ForegroundProperty, "Accent");
        else _awake.Foreground = ThemeService.Ink;
    }

    private void ShowMenu(UIElement anchor)
    {
        var list = new StackPanel { MinWidth = 230 };
        Popup popup = null!;
        void Add(string text, Action action)
        {
            var button = BarButton(text, null, () =>
            {
                popup.IsOpen = false;
                action();
            });
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            list.Children.Add(button);
        }
        void Separator() => list.Children.Add(new Border { Height = 1, Margin = new Thickness(4), Background = (Brush)FindResource("CardBorder") });

        Add("Başlat paneli", StartPanel.Toggle);
        Add("Komut kutusu", _showCommands);
        Add("İndirici…", () => DownloadWindow.Open(_manager));
        Add("Duvar kâğıdı…", () => WallpaperWindow.Open(_manager));
        Add("Widget paneli…", () => PanelWindow.Open(_manager));
        Add(_manager.Hidden ? "Widget'ları göster" : "Widget'ları gizle", () => _manager.SetHidden(!_manager.Hidden));
        foreach (var name in _manager.Settings.Profiles.Keys) Add($"Düzen: {name}", () => _manager.ApplyProfile(name));
        Separator();
        Add("Renk seç", () => _ = ScreenTools.PickColorAsync());
        Add("Ekran parçasını iğnele", () => _ = ScreenTools.PinAsync());
        Add("Ekran görüntüleri klasörü", ScreenTools.OpenFolder);
        Separator();
        Add("Windows ayarları", () => Start("ms-settings:"));
        Add("Görev yöneticisi", () => Start("taskmgr.exe"));
        Add("Ekranı kilitle", () => LockWorkStation());
        Add("Uyku", () => Forms.Application.SetSuspendState(Forms.PowerState.Suspend, false, false));
        Add("Yeniden başlat…", () => Power("yeniden başlatılsın", "/r /t 0"));
        Add("Bilgisayarı kapat…", () => Power("kapatılsın", "/s /t 0"));
        Separator();
        Add("Üst çubuğu gizle", () => _manager.SetTopBar(false));
        Add(_manager.Settings.HideTaskbar ? "Görev çubuğunu göster" : "Görev çubuğunu gizle",
            () => _manager.SetHideTaskbar(!_manager.Settings.HideTaskbar));
        Add("DeskWidgets'tan çık", () => _manager.Exit());

        popup = Popup(anchor, list);
        popup.IsOpen = true;
    }

    private void ShowControlCenter(UIElement anchor)
    {
        var content = ControlCenter.Build(_manager, _assistant, () =>
        {
            if (_openPopup is not null) _openPopup.IsOpen = false;
        }, PinLast);
        _openPopup = Popup(anchor, content);
        _openPopup.IsOpen = true;
    }

    /// <summary>Uygulama adına tıklayınca: son kullanılan pencereyi yerleştir.</summary>
    private void ShowWindowMenu(UIElement anchor)
    {
        if (_active.Last is not { } window) return;
        var list = new StackPanel { MinWidth = 200 };
        Popup popup = null!;
        void Add(string text, Action<IntPtr> action)
        {
            var button = BarButton(text, null, () =>
            {
                popup.IsOpen = false;
                action(window.Handle);
            });
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            list.Children.Add(button);
        }

        Add("Sol yarıya yerleştir", h => WindowArranger.Place(h, WindowPlace.LeftHalf));
        Add("Sağ yarıya yerleştir", h => WindowArranger.Place(h, WindowPlace.RightHalf));
        Add("Ortala", h => WindowArranger.Place(h, WindowPlace.Center));
        Add("Ekranı kapla", WindowArranger.Maximize);
        Add("Küçült", WindowArranger.Minimize);
        Add("Üstte sabitle / bırak", WindowPinner.Toggle);
        Add("Pencereyi kapat", WindowArranger.Close);

        popup = Popup(anchor, list);
        popup.IsOpen = true;
    }

    private void ShowCalendar(UIElement anchor)
    {
        Popup(anchor, CalendarPanel.Build(_manager, _assistant)).IsOpen = true;
    }

    private Popup Popup(UIElement anchor, UIElement content)
    {
        var card = new Border
        {
            Child = content,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(6),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("CardBorder"),
            Background = ThemeService.Tone("#F51C1C22"),
        };
        card.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, ThemeService.Ink);
        return new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 4,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = card,
        };
    }

    private static TextBlock Glyph(string glyph) => new()
    {
        Text = glyph,
        FontFamily = (FontFamily)Application.Current.FindResource("IconFont"),
        FontSize = 14,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private Button BarButton(object content, string? tip, Action? click)
    {
        var button = new Button
        {
            Style = (Style)Application.Current.FindResource("BarButton"),
            Content = content,
            ToolTip = tip,
        };
        if (click is not null) button.Click += (_, _) => click();
        return button;
    }

    private static void Power(string what, string arguments)
    {
        if (Dialogs.Confirm(null, "DeskWidgets", $"Bilgisayar {what} mı? Kaydedilmemiş işlerin kaybolabilir.", "Evet", "Vazgeç", dangerous: true))
            Start("shutdown.exe", arguments);
    }

    private static void Start(string file, string arguments = "")
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Error("Üst çubuk komutu çalıştırılamadı", ex);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();
}

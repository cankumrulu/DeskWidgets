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
public sealed partial class TopBarWindow : Window
{
    private const double BarHeight = 42;

    /// <summary>Panelden açılıp kapatılabilen öğeler.</summary>
    public static readonly (string Key, string Name, string Description)[] Items =
    {
        ("title", L.T("Pencere başlığı"), L.T("Uygulama adının yanındaki başlık.")),
        ("panel", L.T("Üst panel"), L.T("Müzik, takvim, pano, raf…")),
        ("command", L.T("Komut kutusu"), L.T("Ara")),
        ("control", L.T("Denetim merkezi"), L.T("Hızlı ayarlar")),
        ("network", "Wi-Fi", L.T("Ağ bağlantıları")),
        ("clock", L.T("Takvim ve saat"), L.T("Takvim ve hatırlatıcılar")),
        ("media", L.T("Çalan şarkı"), L.T("Şarkı adı ve oynatma düğmeleri.")),
        ("reminder", L.T("Sıradaki hatırlatıcı"), L.T("Kalan süre; yalnızca hatırlatıcı varken.")),
        ("weather", L.T("Hava durumu"), L.T("Hava widget'ındaki şehir.")),
        ("load", L.T("CPU / RAM"), L.T("İşlemci ve bellek kullanımı.")),
        ("screen", L.T("Ekran süresi"), L.T("Bugün ekran başında geçen süre; tıklayınca ayrıntılar.")),
        ("claude", L.T("Claude Code kullanımı"), L.T("Hesap limitleri ve sıfırlanma saatleri.")),
        ("codex", L.T("Codex kullanımı"), L.T("ChatGPT hesabının Codex limitleri ve sıfırlanma saatleri.")),
        ("volume", L.T("Ses"), L.T("Ses düzeyi; tekerlekle ayarlanır.")),
        ("battery", L.T("Pil"), L.T("Pil yüzdesi.")),
        ("download", L.T("İndirici düğmesi"), L.T("Video ya da ses indirme penceresini açar.")),
        ("tools", L.T("Araç düğmeleri"), L.T("Ekran görüntüsü, yazı kopyalama, sabitleme, uyanık tutma.")),
    };
    private static CultureInfo Tr => L.Culture;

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
    private readonly DockPanel _mediaPanel = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _claude = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 };
    private readonly TextBlock _screen = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 };
    private readonly TextBlock _codex = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 };
    private readonly TextBlock _load = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 };
    private readonly TextBlock _battery = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 3) };
    private readonly Button _play;
    private readonly Button _awake;
    private readonly Button _weather;
    private readonly Button _reminder;
    private readonly Button _volume;
    private readonly Button _clock;

    /// <summary>Çubuk yerleşince alt kenarını bildirir.</summary>
    public event Action<Rect>? Placed;

    public TopBarWindow(WidgetManager manager, AssistantService assistant, Action showCommands)
    {
        _manager = manager;
        _assistant = assistant;
        _showCommands = showCommands;

        Title = L.T("DeskWidgets üst çubuk");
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
        SetResourceReference(ForegroundProperty, "TextPrimary");
        FontSize = 12.5;
        SetResourceReference(FontFamilyProperty, "UiFont");
        Background = Brushes.Transparent;
        UseLayoutRounding = true;
        System.Windows.Documents.Typography.SetNumeralAlignment(this, FontNumeralAlignment.Tabular);

        // Sol: menü, açık uygulama, pencere başlığı.
        var left = new DockPanel { LastChildFill = false };
        var menu = BarButton(Glyph(""), L.T("DeskWidgets menüsü"), null);
        menu.Click += (_, _) => ShowMenu(menu);
        DockPanel.SetDock(menu, Dock.Left);
        _app.Margin = new Thickness(0);
        _app.TextTrimming = TextTrimming.CharacterEllipsis;
        var appRow = new StackPanel { Orientation = Orientation.Horizontal };
        appRow.Children.Add(_appIcon);
        appRow.Children.Add(_app);
        var app = BarButton(appRow, L.T("Pencereyi yerleştir"), null);
        app.Click += (_, _) => ShowWindowMenu(app);
        app.Margin = new Thickness(2, 2, 6, 2);
        DockPanel.SetDock(app, Dock.Left);
        left.Children.Add(menu);
        _spots["menu"] = menu;
        var divider = new Border { Width = 1 };
        divider.SetResourceReference(Border.BackgroundProperty, "GlassDivider");
        DockPanel.SetDock(divider, Dock.Left);
        left.Children.Add(divider);
        left.Children.Add(app);
        left.Children.Add(Item("title", _title));

        // Orta: çalan şarkı.
        _song.Text = L.T("Müzik");
        _play = BarButton(Glyph("\uE8D6"), L.T("Müzik"), () =>
        {
            if (_snapshot == null) StepIdle(1);
            else _ = _media.TogglePlayPauseAsync();
        });
        _mediaPanel.Children.Add(_cover);
        _mediaPanel.Children.Add(_play);
        DockPanel.SetDock(_play, Dock.Right);
        _mediaPanel.Cursor = Cursors.Hand;
        _mediaPanel.MouseLeftButtonUp += (_, e) => { if (!_play.IsMouseOver) TogglePlayer(); };
        BuildIdleGestures();
        _song.VerticalAlignment = VerticalAlignment.Center;
        _song.Margin = new Thickness(6, 0, 5, 0);
        _mediaPanel.Children.Add(_song);
        _mediaPanel.Background = Brushes.Transparent;

        // Sağ: araçlar, sistem, ses, pil, saat.
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _reminder = BarButton("", L.T("Sıradaki hatırlatıcı"), null);
        _reminder.Click += (_, _) => ShowCalendar(_reminder);
        right.Children.Add(Item("reminder", _reminder));
        _weather = BarButton("", L.T("Hava durumu"), null);
        _weather.Visibility = Visibility.Collapsed;
        right.Children.Add(Item("weather", _weather));
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(Item("tools", tools));
        var island = BarButton(Glyph("\uE71D"), null, () => IslandWindow.Toggle());
        var command = BarButton(Glyph("\uE721"), null, showCommands);
        right.Children.Add(Item("panel", island));
        right.Children.Add(Item("command", command));
        var download = BarButton(Glyph("\uE896"), L.T("İndirici: video ya da ses indir"), () => DownloadWindow.Open(_manager));
        right.Children.Add(Item("download", download));
        _spots["download"] = download;
        _spots["panel"] = island;
        _spots["command"] = command;
        var center = BarButton(Glyph("\uE9E9"), L.T("Denetim merkezi"), null);
        center.Click += (_, _) => ShowControlCenter(center);
        right.Children.Add(Item("control", center));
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
            island.ToolTip = L.T("Üst panel: müzik, takvim, pano, raf…") + Shortcuts.Suffix(Shortcuts.Panel);
            command.ToolTip = L.T("Komut kutusu") + Shortcuts.Suffix(Shortcuts.Command);
            capture.ToolTip = L.T("Ekran görüntüsü") + Shortcuts.Suffix(Shortcuts.Capture);
            ocr.ToolTip = L.T("Ekrandaki yazıyı kopyala") + Shortcuts.Suffix(Shortcuts.Ocr);
            pin.ToolTip = L.T("Son pencereyi üstte sabitle / bırak") + Shortcuts.Suffix(Shortcuts.Pin);
        };
        _shortcutTips();
        Shortcuts.Changed += _shortcutTips;
        _awake = BarButton(Glyph(""), L.T("Uyanık tut"), () =>
        {
            _assistant.SetKeepAwake(!_assistant.KeepAwake);
            UpdateAwake();
        });
        tools.Children.Add(_awake);
        // Keep adjacent shortcuts equally spaced without changing metric widths.
        foreach (var shortcut in new[] { capture, ocr, pin, _awake, island, command, download, center })
            shortcut.Padding = new Thickness(5,2,5,2);
        var usage = new StackPanel { Orientation = Orientation.Horizontal };
        _load.Width = 65;
        usage.Children.Add(_load);
        usage.Children.Add(_ram);
        right.Children.Add(Item("load", BarButton(usage, L.T("İşlemci ve bellek  ·  tıkla: çalışan programları göster"), () => IslandWindow.Toggle("processes"))));
        right.Children.Add(Item("screen", BarButton(_screen, L.T("Bugünkü ekran süresi  ·  tıkla: ayrıntıları göster"), () =>
        {
            ProcessView.OpenOnScreenTime = true;
            IslandWindow.Toggle("processes");
        })));
        var claude = BarButton(Meter(_claude, _claudeRing), L.T("Claude · tıkla: kullanım ve yenilenme zamanı"), null);
        claude.Click += (_, _) => ShowUsageDetails(claude, codex: false);
        right.Children.Add(Item("claude", claude));
        var codex = BarButton(Meter(_codex, _codexRing), L.T("Codex · tıkla: kullanım ve yenilenme zamanı"), null);
        codex.Click += (_, _) => ShowUsageDetails(codex, codex: true);
        right.Children.Add(Item("codex", codex));
        UsageService.Changed += UpdateUsage;
        UpdateUsage();
        _volume = BarButton(Glyph("\uE767"), L.T("Ses"), null);
        _volume.Click += (_, _) => ShowMixer(_volume);
        _volume.MouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Middle) return;
            e.Handled = true;
            VolumeService.ToggleMute("");
            UpdateVolume();
        };
        _volume.MouseWheel += (_, e) =>
        {
            e.Handled = true;
            double change = WheelChange(e.Delta, Keyboard.Modifiers.HasFlag(ModifierKeys.Control), ref _wheelRest);
            if (change == 0 || VolumeService.Get("") is not { } state) return;
            VolumeService.SetLevel("", state.Level + change);
            UpdateVolume();
        };
        right.Children.Add(Item("volume", _volume));
        right.Children.Add(Item("network", BarButton(_network, L.T("Ağ bağlantıları"), () => Start("ms-availablenetworks:", ""))));
        right.Children.Add(Item("battery", _battery));
        _clock = BarButton("", L.T("Takvim ve hatırlatıcılar"), null);
        _clock.Click += (_, _) => ShowCalendar(_clock);
        right.Children.Add(Item("clock", _clock));
        _spots["clock"] = _clock;

        var grid = new Grid { ClipToBounds = true, Margin = new Thickness(9,5,9,5) };
        var media = Item("media", _mediaPanel);
        media.ClipToBounds = true;
        media.HorizontalAlignment = HorizontalAlignment.Center;
        media.Padding = new Thickness(9,0,9,0);
        media.BorderThickness = new Thickness(1);
        media.CornerRadius = new CornerRadius(16);
        media.SetResourceReference(Border.BackgroundProperty, "GlassSurface");
        media.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        var leftShell = Glass.Capsule(left);
        leftShell.HorizontalAlignment = HorizontalAlignment.Left;
        _rightShell = Glass.Capsule(right);
        _rightShell.HorizontalAlignment = HorizontalAlignment.Right;
        grid.Children.Add(leftShell);
        grid.Children.Add(media);
        grid.Children.Add(_rightShell);
        _layoutLeft = left;
        _layoutRight = right;
        _overflow = BarButton("⋯", L.T("Diğer öğeler · dar alanda buraya taşınır"), null);
        _overflow.Visibility = Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(_overflow, "Diğer öğeler");
        _overflow.Click += (_, _) => ShowOverflow();
        right.Children.Add(_overflow);
        _spots["overflow"] = _overflow;
        QuickActions(app,download);
        Content = grid;
        SizeChanged += (_, _) => UpdateResponsiveLayout();

        ApplyItems();
        _manager.Changed += ApplyItems;
        FocusMode.Changed += ApplyItems;

        SourceInitialized += (_, _) =>
        {
            _appBar = new AppBar(this, BarHeight, () => DisplayLayout.Resolve(_manager.Settings.TopBarMonitor));
            _appBar.Positioned += () => Placed?.Invoke(_appBar.Bounds);
            // SetWindowPos can dispatch Loaded before the AppBar constructor returns.
            Placed?.Invoke(_appBar.Bounds);
        };
        Loaded += (_, _) =>
        {
            Tick();
            _timer.Start();
            _media.Changed += () => Dispatcher.BeginInvoke(UpdateMedia);
            SyncMedia();
        };
        _timer.Tick += (_, _) => Tick();
        // Ayrılan alan, pencere yok edilmeden önce geri verilmeli (Closed'da tutamaç artık geçersiz).
        Closing += (_, _) => _appBar?.Dispose();
        Closed += (_, _) =>
        {
            _closed = true;
            SyncEvents();
            if (_openPopup is not null) _openPopup.IsOpen = false;
            Shortcuts.Changed -= _shortcutTips;
            _timer.Stop();
            _manager.Changed -= ApplyItems;
            FocusMode.Changed -= ApplyItems;
            UsageService.Changed -= UpdateUsage;
            _media.Dispose();
        };
    }

    private void Tick()
    {
        // Tam ekran oyun/video varken çubuk çekilsin.
        bool fullscreen = _manager.Cinema || FullscreenDetector.IsFullscreenAppActive(monitorDeviceName: DisplayLayout.Resolve(_manager.Settings.TopBarMonitor).DeviceName);
        var visibility = fullscreen ? Visibility.Hidden : Visibility.Visible;
        if (Visibility != visibility) Visibility = visibility;
        if (fullscreen) { ClearEvent(); if (_openPopup is not null) _openPopup.IsOpen = false; ClosePlayer(); return; }

        RefreshVisibleBar();
    }

    private long _layoutMinute = -1;
    private void RefreshVisibleBar()
    {
        TickEvents();
        if (_ticks % 2 == 0) _refreshQuick?.Invoke();
        var info = _active.Read();
        UpdatePlayer();
        UpdateNetwork();
        var appName = info?.App ?? L.T("Masaüstü");
        var title = info?.Title ?? "";
        bool changed = _app.Text != appName || _title.Text != title;
        _app.Text = appName;
        _title.Text = title;
        ShowAppIcon(info?.Path);
        bool Shown(string key) => !_manager.Settings.HiddenBarItems.Contains(key);
        if (Shown("reminder"))
        {
            var previous=_reminder.Content;
            var state=_reminder.Visibility;
            UpdateReminder();
            changed |= state!=_reminder.Visibility || !Equals(previous,_reminder.Content);
        }
        if (_ticks++ % 4 != 0)
        {
            if (changed) UpdateResponsiveLayout();
            return;
        }

        var cpu = Shown("load") ? _stats.ReadCpu() : null;
        var memory = Shown("load") ? SystemStats.ReadMemory() : null;
        int screenSeconds = Shown("screen") ? ScreenTime.Shared.Day(DateTime.Now).Active : 0;
        _screen.Text = L.T("Ekran ") + (screenSeconds < 60 ? L.Language == "en" ? L.T("0m") : L.T("0d") : ScreenTime.Format(screenSeconds / 60 * 60));
        SetLoad(cpu ?? 0, memory is { } m ? 100.0 * m.Used / m.Total : 0);
        if (WeatherWanted() && DateTime.Now >= _weatherAt) _ = UpdateWeatherAsync();
        ShowIdle();
        if (!_manager.Settings.HiddenBarItems.Contains("volume")) UpdateVolume();
        var batteryState=_battery.Visibility;
        if (Shown("battery")) UpdateBattery();
        UpdateAwake();

        // Percentages live in fixed-width slots. Don't alternate wide/compact layout
        // every two seconds when only their values changed.
        long minute=DateTime.Now.Ticks/TimeSpan.TicksPerMinute;
        if (changed || minute!=_layoutMinute || batteryState!=_battery.Visibility)
        {
            _layoutMinute=minute;
            UpdateResponsiveLayout();
        }
        else
        {
            var previousWidths=(_claude.Width,_codex.Width);
            RenderUsage();
            if (previousWidths!=(_claude.Width,_codex.Width)) UpdateResponsiveLayout();
            else foreach (var row in _overflowRows) row.Text.Text=OverflowSummary(row.Key);
        }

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
        var holder = key == "media" ? new GlassBorder { Child = element } : new Border { Child = element };
        _items[key] = holder;
        return holder;
    }

    private void ApplyItems()
    {
        if (_refreshQuick != null && _openPopup != null) _openPopup.IsOpen=false;
        ArrangeItems();
        SyncEvents();
        if (IsLoaded) SyncMedia();
        _appBar?.Position();
        // Tam ekran denetimi bir sonraki turda son sözü söyler.
        // Kurulurken Visibility'ye dokunmak pencereyi erkenden açar.
        if (IsLoaded) Visibility = _manager.Cinema ? Visibility.Hidden : Visibility.Visible;
        foreach (var (key, element) in _items)
            element.Visibility = Off(key) ? Visibility.Collapsed : Visibility.Visible;
        UpdateResponsiveLayout();
    }

    private bool Off(string key) => _manager.Settings.HiddenBarItems.Contains(key) || FocusMode.Active && !FocusMode.Keeps(key);

    private void PinLast()
    {
        if (_active.Last is { } last) WindowPinner.Toggle(last.Handle);
    }

    private void UpdateReminder()
    {
        var next = _manager.Settings.Reminders.MinBy(r => r.When);
        var now = DateTime.Now;
        // Takvim etkinliği (bağlıysa): sürüyor ya da 12 saat içinde başlıyor; hatırlatıcıdan önceyse o gösterilir.
        var ev = CalendarFeed.Next(now, TimeSpan.FromHours(12));
        if (ev is not null && (next is null || ev.Start <= next.When))
        {
            string title = ev.Title.Length > 22 ? ev.Title[..21] + "…" : ev.Title;
            var until = ev.Start - now;
            string when = until <= TimeSpan.Zero ? "şimdi" : until.TotalHours >= 1 ? $"{ev.Start:HH:mm}" : $"{Math.Ceiling(until.TotalMinutes):F0} dk";
            _reminder.Content = L.F($"📅 {when} · {title}");
            _reminder.ToolTip = L.F($"{ev.Title}\n{ev.Start:d MMM HH:mm}–{ev.End:HH:mm}") + (ev.JoinUrl is null ? "" : L.T("\nKatılmak için takvimi aç."));
            _reminder.Visibility = Visibility.Visible;
            return;
        }
        _reminder.ToolTip = L.T("Sıradaki hatırlatıcı");
        _reminder.Visibility = next is null ? Visibility.Collapsed : Visibility.Visible;
        if (next is null) return;
        var left = next.When - now;
        _reminder.Content = left.TotalHours >= 1 ? L.F($"⏰ {next.When:HH:mm}")
            : left.TotalMinutes >= 1 ? L.F($"⏰ {Math.Ceiling(left.TotalMinutes):F0} dk")
            : L.F($"⏰ {Math.Max(0, left.Seconds)} sn");
    }

    /// <summary>Hava widget'ında seçili şehrin sıcaklığı; widget kapalı olsa da.</summary>
    private async Task UpdateWeatherAsync()
    {
        _weatherAt = DateTime.Now.AddMinutes(15);
        if (!WeatherWanted())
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
            _weather.Content = L.F($"{icon} {Math.Round(data.Temperature):F0}°");
            _weather.ToolTip = L.F($"{_place.Value.Location.Name}: {text}, hissedilen {Math.Round(data.FeelsLike):F0}°");
            _weather.Visibility = Visibility.Visible;
            _weatherCard = $"{Math.Round(data.Temperature):F0}°  {text} · {_place.Value.Location.Name}";
            ShowIdle();
            UpdateResponsiveLayout();
        }
        catch (Exception ex)
        {
            Logger.Error("Üst çubuk hava durumunu alamadı", ex);
            _weatherCard = null; // Çevrimdışıyken eski hava kartı güncelmiş gibi gösterilmez.
            _weatherAt = DateTime.Now.AddMinutes(2);
        }
    }

    private bool _mediaStarted, _startingMedia;
    private async void SyncMedia()
    {
        if (_startingMedia || _closed) return;
        if (_manager.Settings.HiddenBarItems.Contains("media"))
        {
            ClosePlayer();
            if (_mediaStarted) _media.Dispose();
            _mediaStarted = false;
            _cover.Source = null;
            _snapshot = null;
            return;
        }
        if (_mediaStarted) return;
        _startingMedia = true;
        try
        {
            await _media.InitAsync();
            if (_closed || _manager.Settings.HiddenBarItems.Contains("media")) _media.Dispose();
            else _mediaStarted = true;
        }
        catch (Exception ex) { Logger.Error("Üst çubuk medya bilgisini alamadı", ex); }
        finally { _startingMedia = false; }
    }

    private async void UpdateMedia()
    {
        if (_closed || _manager.Settings.HiddenBarItems.Contains("media")) return;
        var snapshot = await _media.GetSnapshotAsync();
        if (_closed || _manager.Settings.HiddenBarItems.Contains("media")) return;
        if (snapshot is { IsPlaying:true } && _snapshot is { } previous &&
            (previous.Title!=snapshot.Title || previous.Artist!=snapshot.Artist))
            ShowEvent("song",snapshot.Title+"  ·  "+snapshot.Artist,null);
        bool samePresentation = _snapshot?.Title==snapshot?.Title && _snapshot?.Artist==snapshot?.Artist &&
            _snapshot?.IsPlaying==snapshot?.IsPlaying && ReferenceEquals(_snapshot?.Art,snapshot?.Art);
        _snapshot = snapshot;
        if (samePresentation && snapshot!=null && _song.Text==snapshot.Title)
        {
            UpdatePlayer();
            return;
        }
        _song.ToolTip = null;
        _cover.Source = snapshot?.Art;
        _cover.Visibility = snapshot?.Art == null ? Visibility.Collapsed : Visibility.Visible;
        _play.ToolTip = snapshot == null ? L.T("Müzik") : L.T("Oynat / duraklat");
        if (snapshot is null)
        {
            ClosePlayer();
            ShowIdle();
            UpdateResponsiveLayout();
            return;
        }
        LeaveIdle();
        _song.Text = snapshot.Title;
        _song.ToolTip = snapshot.Artist;
        var symbol = Glyph(snapshot.IsPlaying ? "" : "");
        symbol.Foreground = Brushes.Black;
        symbol.FontSize = 12;
        symbol.HorizontalAlignment = HorizontalAlignment.Center;
        symbol.VerticalAlignment = VerticalAlignment.Center;
        _play.Content = new Border { Width=22, Height=22, CornerRadius=new CornerRadius(11), Background=Brushes.White, Child=symbol };
        UpdatePlayer();
        UpdateResponsiveLayout();
    }

    private void UpdateVolume()
    {
        if (VolumeService.Get("") is not { } state) return;
        if (_volume.Content is not StackPanel content)
        {
            content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(Glyph(""));
            content.Children.Add(new TextBlock { VerticalAlignment = VerticalAlignment.Center });
            _volume.Content = content;
        }
        ((TextBlock)content.Children[0]).Text = state.Muted ? "" : "";
        ((TextBlock)content.Children[1]).Text = L.F($" %{state.Level * 100:F0}");
    }

    private string? _pinKey;
    private long _nextPin;
    private DeviceBattery.Device? _pinnedBattery;

    private async Task RefreshPinned(string key)
    {
        var devices=await DeviceBattery.ReadAsync();
        if (_manager.Settings.EarbudScan) devices.AddRange(await PeripheralPower.Earbuds());
        if (_closed || _pinKey!=key || _manager.Settings.PeripheralPin!=key) return;
        _pinnedBattery=devices.FirstOrDefault(d=>d.Key==key);
        if (_pinnedBattery?.LastSeen!=null) _nextPin=Environment.TickCount64+10000;
        UpdateBattery();
        UpdateResponsiveLayout();
    }

    private void UpdateBattery()
    {
        var s=_manager.Settings;
        if (_pinKey!=s.PeripheralPin)
        {
            _pinKey=s.PeripheralPin;
            _pinnedBattery=null;
            _nextPin=0;
        }
        if (!string.IsNullOrEmpty(_pinKey) && Environment.TickCount64>=_nextPin)
        {
            _nextPin=Environment.TickCount64+(_pinnedBattery?.LastSeen!=null?10000:120000);
            _=RefreshPinned(_pinKey);
        }
        if (_pinnedBattery is {} d)
        {
            _battery.Visibility=Visibility.Visible;
            _battery.Text="◉ "+d.Label;
            _battery.ToolTip=s.PeripheralNames.GetValueOrDefault(d.Key,d.Name)+" · "+PeripheralPower.Details(d);
            return;
        }
        _battery.ToolTip=L.T("Sol tık: cihazlar ve pil · Sağ tık: denetim merkezi");
        var power = Forms.SystemInformation.PowerStatus;
        bool none = power.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery);
        _battery.Visibility = none ? Visibility.Collapsed : Visibility.Visible;
        var plug = power.PowerLineStatus == Forms.PowerLineStatus.Online ? " ⚡" : "";
        _battery.Text = L.F($"Pil %{power.BatteryLifePercent * 100:F0}{plug}");
    }

    private void UpdateUsage()
    {
        UpdateResponsiveLayout();
    }

    private void RenderUsage()
    {
        var now = DateTime.Now;
        SetUsage(_claude, "Claude", UsageService.ClaudeAccountLimits, UsageService.ProviderStatus(false, now), now, _compact);
        SetUsage(_codex, "Codex", UsageService.CodexLimits, UsageService.ProviderStatus(true, now), now, _compact);
    }

    private void SetUsage(TextBlock label, string name, RateLimitSnapshot? limits, UsageProviderStatus status, DateTime now, bool compact)
    {
        var current = limits?.Session is { } s && s.Resets > now ? s : limits?.Week;
        (label == _claude ? _claudeRing : _codexRing).Set(current is { } v && v.Resets > now ? v.Percent : 0);
        label.Width = status.Connection == UsageConnection.Ready && current == limits?.Session ? 74 : compact ? 100 : 144;
        int mode = _manager.Settings.BarUsageMode;
        label.Text = status.BarText(name, limits, now, mode != 3);
        if (mode == 1) label.Width = 0;
        if (mode == 2 && current is { } value && value.Resets > now)
        {
            label.Width = 43;
            label.Text = L.Language == "en" ? $"{value.Percent:0}%" : $"%{value.Percent:0}";
        }
        if (mode == 3) label.Width = 166;
        var details = new List<string> { status.Label, status.Detail };
        if (limits?.Session is { } session && session.Resets > now)
            details.Add($"5 saatlik: %{session.Percent:0} · {FormatReset(session.Resets, now)} yenilenir");
        if (limits?.Week is { } week && week.Resets > now)
            details.Add($"Haftalık: %{week.Percent:0} · {FormatReset(week.Resets, now)} yenilenir");
        if (limits is not null) details.Add($"Son başarılı veri: {limits.Updated:dd.MM HH:mm}");
        label.ToolTip = string.Join("\n", details);
    }

    private static string FormatReset(DateTime resets, DateTime now) =>
        resets.ToString(resets.Date == now.Date ? "HH:mm" : "d MMM ddd HH:mm", Tr);

    private void ShowUsageDetails(UIElement anchor, bool codex)
    {
        anchor = VisibleAnchor(anchor);
        if (_openPopup?.IsOpen == true && ReferenceEquals(_openPopup.PlacementTarget, anchor))
        {
            _openPopup.IsOpen = false;
            return;
        }
        if (_openPopup is not null) _openPopup.IsOpen = false;
        UsageDetailsView view = null!;
        void Update()
        {
            var status = UsageService.ProviderStatus(codex);
            view.Update(codex ? UsageService.CodexLimits : UsageService.ClaudeAccountLimits,
                codex ? CodexUsage.Problem : AccountUsage.Problem,
                DateTime.Now, status.Refreshing, status.NextAttempt, status);
        }
        view = new UsageDetailsView(codex ? "Codex" : "Claude", () =>
        {
            UsageService.RefreshAccount(codex);
            Update();
        });
        Update();
        var popup = Popup(anchor, view);
        _openPopup = popup;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Update();
        popup.Opened += (_, _) =>
        {
            UsageService.Changed += Update;
            timer.Start();
        };
        popup.Closed += (_, _) =>
        {
            timer.Stop();
            UsageService.Changed -= Update;
            if (_openPopup == popup) _openPopup = null;
        };
        popup.IsOpen = true;
    }

    private void UpdateAwake()
    {
        _awake.ToolTip = _assistant.KeepAwake ? L.T("Açık: ekran kapanmayacak, ekran koruyucu başlamayacak.") : L.T("Uyanık tut");
        if (_assistant.KeepAwake) _awake.SetResourceReference(ForegroundProperty, "Accent");
        else _awake.SetResourceReference(ForegroundProperty, "TextPrimary");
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

        Add(L.T("Başlat paneli"), StartPanel.Toggle);
        Add(L.T("Komut kutusu"), _showCommands);
        Add(L.T("İndirici…"), () => DownloadWindow.Open(_manager));
        Add(L.T("Telefona gönder (QR)…"), PhoneShare.Choose);
        Add(L.T("Telefondan al (QR)…"), PhoneShare.Receive);
        Add(L.T("Duvar kâğıdı…"), () => WallpaperWindow.Open(_manager));
        Add(L.T("Widget paneli…"), () => PanelWindow.Open(_manager));
        Add(L.T("Çalışma alanları…"), () => WorkspaceWindow.Open(_manager));
        Add(_manager.Hidden ? L.T("Widget'ları göster") : L.T("Widget'ları gizle"), () => _manager.SetHidden(!_manager.Hidden));
        foreach (var name in _manager.Settings.Profiles.Keys) Add(L.F($"Düzen: {name}"), () => _manager.ApplyProfile(name));
        Separator();
        Add(L.T("Renk seç"), () => _ = ScreenTools.PickColorAsync());
        Add(L.T("Ekran parçasını iğnele"), () => _ = ScreenTools.PinAsync());
        Add(L.T("Ekran görüntüleri klasörü"), ScreenTools.OpenFolder);
        Separator();
        Add(L.T("Windows ayarları"), () => Start("ms-settings:"));
        Add(L.T("Görev yöneticisi"), () => Start("taskmgr.exe"));
        Add(L.T("Ekranı kilitle"), () => LockWorkStation());
        Add(L.T("Uyku"), () => Forms.Application.SetSuspendState(Forms.PowerState.Suspend, false, false));
        Add(L.T("Yeniden başlat…"), () => Power("yeniden başlatılsın", "/r /t 0"));
        Add(L.T("Bilgisayarı kapat…"), () => Power("kapatılsın", "/s /t 0"));
        Separator();
        Add(L.T("Üst çubuğu gizle"), () => _manager.SetTopBar(false));
        Add(_manager.Settings.HideTaskbar ? L.T("Görev çubuğunu göster") : L.T("Görev çubuğunu gizle"),
            () => _manager.SetHideTaskbar(!_manager.Settings.HideTaskbar));
        Add(L.T("DeskWidgets'tan çık"), () => _manager.Exit());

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
        if (_active.Read() is not { } window) return;
        if (_openPopup!=null) _openPopup.IsOpen=false;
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

        Add(L.T("Sol yarıya yerleştir"), h => WindowArranger.Place(h, WindowPlace.LeftHalf));
        Add(L.T("Sağ yarıya yerleştir"), h => WindowArranger.Place(h, WindowPlace.RightHalf));
        Add(L.T("Ortala"), h => WindowArranger.Place(h, WindowPlace.Center));
        Add(L.T("Ekranı kapla"), WindowArranger.Maximize);
        Add(L.T("Küçült"), WindowArranger.Minimize);
        if (System.Windows.Forms.Screen.AllScreens.Length > 1) Add(L.T("Sonraki ekrana taşı"), WindowArranger.NextMonitor);
        Add(L.T("Üstte sabitle / bırak"), WindowPinner.Toggle);
        Add(L.T("Pencereyi kapat"), WindowArranger.Close);

        popup = Popup(anchor, list);
        _openPopup=popup;
        popup.Closed+=(_,_)=>{ if (_openPopup==popup) _openPopup=null; };
        popup.IsOpen = true;
    }

    private void ShowMixer(UIElement anchor)
    {
        if (_openPopup != null) _openPopup.IsOpen = false;
        var popup = Popup(anchor, ControlCenter.Mixer());
        _openPopup = popup;
        popup.Closed += (_, _) => { if (_openPopup == popup) _openPopup = null; UpdateVolume(); };
        popup.IsOpen = true;
    }

    private void ShowCalendar(UIElement anchor)
    {
        Popup(anchor, CalendarPanel.Build(_manager, _assistant)).IsOpen = true;
    }

    private Popup Popup(UIElement anchor, UIElement content)
    {
        var card = new GlassBorder
        {
            Child = content,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(6),
            BorderThickness = new Thickness(1),
            BorderBrush = (Brush)FindResource("CardBorder"),
            Background = ThemeService.Tone("#F51C1C22"),
        };
        card.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        card.SetResourceReference(Border.BackgroundProperty, "GlassPopup");
        card.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "TextPrimary");
        var popup = new Popup
        {
            PlacementTarget = VisibleAnchor(anchor),
            Placement = PlacementMode.Bottom,
            VerticalOffset = 4,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = card,
        };
        // Yalnızca açılış yumuşak; kapanış gecikmez.
        if (SystemParameters.ClientAreaAnimation)
            popup.Opened += (_, _) => card.BeginAnimation(OpacityProperty,
                new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
        return popup;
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
            Padding = new Thickness(4,2,4,2),
            Content = content,
            ToolTip = tip,
        };
        if (click is not null) button.Click += (_, _) => click();
        return button;
    }

    private static void Power(string what, string arguments)
    {
        if (Dialogs.Confirm(null, L.T("DeskWidgets"), L.F($"Bilgisayar {what} mı? Kaydedilmemiş işlerin kaybolabilir."), L.T("Evet"), "Vazgeç", dangerous: true))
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

using System.Windows;
using System.Windows.Threading;

namespace DeskWidgets.Core;

/// <summary>Widget pencerelerini oluşturur, kaldırır ve ayarları kaydeder.</summary>
public sealed class WidgetManager
{
    private readonly List<WidgetWindow> _windows = new();
    private readonly DispatcherTimer _fullscreenTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private bool _userHidden;
    private bool _fullscreenHidden;

    public AppSettings Settings { get; }
    private readonly Action<AppSettings> _save;
    internal WorkspaceService Workspaces { get; }
    public DeskWidgets.Tools.ClipboardHistoryService? ClipboardHistory { get; internal set; }

    /// <summary>Widget eklendi/kaldırıldı ya da genel ayar değişti.</summary>
    public event Action? Changed;

    /// <summary>Açık olan ilk T türü widget.</summary>
    public T? Find<T>() where T : WidgetBase => _windows.Select(w => w.Widget).OfType<T>().FirstOrDefault();

    public bool Has(string type) => _windows.Any(w => w.Config.Type == type);

    public void RemoveAll(string type)
    {
        foreach (var window in _windows.Where(w => w.Config.Type == type).ToList())
            Remove(window);
    }

    public WidgetManager() : this(SettingsStore.Load()) { }

    internal WidgetManager(AppSettings settings, Action<AppSettings>? save = null)
    {
        Settings = settings;
        _save = save ?? SettingsStore.Save;
        Workspaces = new WorkspaceService(settings, Save);
        _fullscreenTimer.Tick += (_, _) => CheckFullscreen();
    }

    public void RestoreAll()
    {
        MigrateLyricsWidget();
        ThemeService.Apply(Settings);
        SyncPalette();
        if (Settings.HideOnFullscreen) _fullscreenTimer.Start();

        foreach (var config in Settings.Widgets.ToList())
            Open(config);

        if (!Settings.FirstRunDone)
        {
            // İlk açılış: üç widget'ı sağ üst köşeye alt alta diz.
            Settings.FirstRunDone = true;
            var area = SystemParameters.WorkArea;
            double top = area.Top + 16;
            foreach (var (type, height) in new[] { ("clock", 150.0), ("weather", 250.0), ("nowplaying", 150.0) })
            {
                Add(type, new Point(area.Right - 380, top));
                top += height;
            }
        }
        Save();
    }

    /// <summary>Eski ayrı "Şarkı Sözleri" widget'ı artık medya widget'ının içinde.</summary>
    private void MigrateLyricsWidget()
    {
        var old = Settings.Widgets.FirstOrDefault(w => w.Type == "lyrics");
        if (old is null) return;

        foreach (var media in Settings.Widgets.Where(w => w.Type == "nowplaying"))
        {
            media.Settings["showLyrics"] = "true";
            if (old.Settings.TryGetValue("offsetMs", out var offset)) media.Settings["offsetMs"] = offset;
        }
        Settings.Widgets.RemoveAll(w => w.Type == "lyrics");
        Save();
    }

    public void Add(string type, Point? position = null)
    {
        // Daha önce kaldırılan aynı türden widget varsa içeriği ve yeriyle geri getir.
        var config = Settings.Removed.LastOrDefault(w => w.Type == type);
        if (config is not null)
        {
            Settings.Removed.Remove(config);
        }
        else
        {
            var pos = position ?? FindFreeSpot();
            config = new WidgetConfig { Type = type, Left = pos.X, Top = pos.Y };
        }
        SetHidden(false);
        Settings.Widgets.Add(config);
        Open(config);
        Save();
        Changed?.Invoke();
    }

    private void Open(WidgetConfig config)
    {
        var descriptor = WidgetRegistry.Find(config.Type);
        if (descriptor is null)
        {
            Logger.Error($"Bilinmeyen widget türü atlandı: {config.Type}");
            return;
        }

        try
        {
            var widget = descriptor.Create();
            if (widget is Widgets.Calendar.CalendarWidget calendar)
            {
                calendar.Reminders = () => Settings.Reminders;
                calendar.Add = reminder => ChangeReminder(null, reminder);
            }
            if (widget is Widgets.Todo.TodoWidget todo)
                todo.Remind = ChangeReminder;
            if (widget is DeskWidgets.Widgets.ClipboardHistory.ClipboardWidget clipboard)
                clipboard.UseHistory(ClipboardHistory);
            widget.Config = config;
            widget.SettingsChanged += (_, _) => Save();

            var window = new WidgetWindow(widget, this, descriptor.DisplayName);
            _windows.Add(window);
            window.Show();
        }
        catch (Exception ex)
        {
            Logger.Error($"Widget açılamadı: {config.Type}", ex);
        }
    }

    public void Remove(WidgetWindow window)
    {
        _windows.Remove(window);
        window.Close(); // Önce kapat: widget son halini ayarlara yazsın.
        Settings.Widgets.Remove(window.Config);
        Settings.Removed.Add(window.Config);
        Save();
        Changed?.Invoke();
    }

    public bool Hidden => _userHidden || _fullscreenHidden || Cinema;

    /// <summary>Sinematik masaüstü: widget'lar, Dock, üst çubuk ve masaüstü simgeleri gizli; yalnızca duvar kâğıdı kalır.</summary>
    public bool Cinema { get; private set; }

    public void SetCinema(bool on)
    {
        if (on == Cinema) return;
        Cinema = on;
        if (on) Settings.CinemaHidIcons = DesktopKeeper.ShowIcons(false);
        else RestoreIcons();
        ApplyVisibility();
        Save();
        Changed?.Invoke();
    }

    /// <summary>Simgeleri yalnızca biz gizlediysek geri getirir; uygulama sinemada kapanmış olsa da sonraki açılışta çalışır.</summary>
    internal void RestoreIcons()
    {
        if (!Settings.CinemaHidIcons) return;
        DesktopKeeper.ShowIcons(true);
        Settings.CinemaHidIcons = false;
    }

    public void SetHidden(bool hidden)
    {
        if (!hidden) SetCinema(false);
        _userHidden = hidden;
        if (!hidden) _fullscreenHidden = false;
        ApplyVisibility();
    }

    private void ApplyVisibility()
    {
        foreach (var window in _windows)
        {
            if (Hidden) window.Hide();
            else window.Show();
        }
    }

    private void CheckFullscreen()
    {
        bool fullscreen = FullscreenDetector.IsFullscreenAppActive();
        if (fullscreen == _fullscreenHidden) return;
        _fullscreenHidden = fullscreen;
        ApplyVisibility();
    }

    public void SetHideOnFullscreen(bool enabled)
    {
        Settings.HideOnFullscreen = enabled;
        if (enabled) _fullscreenTimer.Start();
        else
        {
            _fullscreenTimer.Stop();
            _fullscreenHidden = false;
            ApplyVisibility();
        }
        Save();
        Changed?.Invoke();
    }

    internal void SetBarOrder(List<string> order)
    {
        Settings.BarOrder = order;
        Save();
        Changed?.Invoke();
    }

    public void SetBarItem(string item, bool visible)
    {
        Settings.BarProfile = "";
        Settings.HiddenBarItems.Remove(item);
        if (!visible) Settings.HiddenBarItems.Add(item);
        Save();
        Changed?.Invoke();
    }

    /// <summary>Uygulamayı kapatır; tepsi ikonu görünmediğinde menülerden çağrılır.</summary>
    public Action Exit { get; set; } = () => { };
    public Action Restart { get; set; } = () => { };

    public void SetHideTaskbar(bool hide)
    {
        Settings.HideTaskbar = hide;
        if (hide) Settings.Dock = true; // Görev çubuğunun yerini Dock alır.
        Save();
        Changed?.Invoke();
    }

    public void SetDock(bool enabled)
    {
        Settings.Dock = enabled;
        Save();
        Changed?.Invoke();
    }

    public void SetStartWinKey(bool enabled)
    {
        Settings.StartWinKey = enabled;
        Save();
        Changed?.Invoke();
    }

    public void SetTopBar(bool enabled)
    {
        Settings.TopBar = enabled;
        Save();
        Changed?.Invoke();
    }

    /// <summary>Üst çubuğun altında kalan widget'ları aşağı iter.</summary>
    public void KeepBelow(Rect bar)
    {
        foreach (var window in _windows)
        {
            var bounds = DisplayLayout.Bounds(window);
            if (bounds.Width == 0 || bounds.Right <= bar.Left || bounds.Left >= bar.Right ||
                bounds.Top >= bar.Bottom || bounds.Bottom <= bar.Top) continue;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
            window.Top += (bar.Bottom - bounds.Top) / dpi.DpiScaleY - WidgetWindow.ShadowMargin * window.Scale;
        }
    }

    public void SetMonitor(string deviceName, bool dock)
    {
        if (dock) Settings.DockMonitor = deviceName;
        else Settings.TopBarMonitor = deviceName;
        Save();
        Changed?.Invoke();
    }

    public void UpdateDockBehavior()
    {
        Save();
        Changed?.Invoke();
    }

    /// <summary>Hatırlatıcı kaldırır, ekler ya da değiştirir ve kaydeder.</summary>
    internal void ChangeReminder(Reminder? remove, Reminder? add)
    {
        if (remove is not null) Settings.Reminders.Remove(remove);
        if (add is not null) Settings.Reminders.Add(add);
        Save();
    }

    public void SetTheme(string? accent = null, string? card = null, string? bar = null, int? radius = null, string? font = null,
        string? style = null, string? tone = null, bool? palette = null, bool? cursorLight = null)
    {
        // Elle seçilen renk, otomatik paletin ve tonun önüne geçer.
        if (accent is not null || card is not null) Settings.WallpaperPalette = false;
        if (card is not null) Settings.ThemeTone = "";
        if (style is not null) Settings.ThemeStyle = style;
        // Elle renk seçen kullanıcı hazır temadan çıkmak ister; yoksa seçimi görünmez.
        else if ((accent is not null || card is not null) && ThemeService.Presets.ContainsKey(Settings.ThemeStyle))
            Settings.ThemeStyle = "glass";
        if (tone is not null) Settings.ThemeTone = tone;
        if (palette is not null) Settings.WallpaperPalette = palette.Value;
        if (cursorLight is not null) Settings.CursorLight = cursorLight.Value;
        if (accent is not null) Settings.Accent = accent;
        if (card is not null) Settings.CardColor = card;
        if (bar is not null) Settings.BarColor = bar;
        if (radius is not null) Settings.CardRadius = radius.Value;
        if (font is not null) Settings.FontName = font;
        RefreshTheme();
        SyncPalette();
        Save();
    }

    private void SyncPalette() => WallpaperPalette.Sync(Settings, RefreshTheme);

    private void RefreshTheme()
    {
        bool light = ThemeService.Light;
        ThemeService.Apply(Settings);
        // Koddan kurulan pencereler renklerini açılırken alır.
        if (light != ThemeService.Light)
            ToastWindow.Ask(ThemeService.Light ? "Açık temaya geçildi" : "Koyu temaya geçildi",
                "Her yere uygulanması için DeskWidgets yeniden başlatılmalı.", ("Yeniden başlat", false, () => Restart()));
        Changed?.Invoke();
    }

    public void SetScale(double scale)
    {
        Settings.Scale = scale;
        foreach (var window in _windows) window.ApplyScale(scale);
        Save();
        Changed?.Invoke();
    }

    public void SetOpacityAll(double opacity)
    {
        foreach (var window in _windows) window.Opacity = window.Config.Opacity = opacity;
        Save();
        Changed?.Invoke();
    }

    /// <summary>Widget'ları bulundukları tarafın kenarına, sütunlar halinde ve çakışmadan dizer.</summary>
    public void Arrange()
    {
        SetHidden(false);
        ArrangeWindows(_windows);
    }

    private static Rect UsableArea(bool dock)
    {
        var area = SystemParameters.WorkArea;
        // Dock kendiliğinden gizlense de açıldığında kartların altını kapatmasın.
        if (dock) area.Height = Math.Max(200, area.Height - 70);
        return area;
    }

    private static Rect Box(WidgetWindow w) => new(w.Left, w.Top, w.ActualWidth, w.ActualHeight);

    private void ArrangeWindows(IEnumerable<WidgetWindow> windows)
    {
        foreach (var window in windows) window.UpdateLayout();
        // Robot kendi gezer; yerinden oynatılmaz, kartlar onun üstünde durur.
        var cards = windows.Where(w => w.Config.Type != "robot" && w.ActualWidth > 0).ToList();
        var robots = windows.Where(w => w.Config.Type == "robot").Select(Box).ToList();
        var places = WidgetLayout.Arrange(UsableArea(Settings.Dock), cards.Select(Box).ToList(), robots);
        for (int i = 0; i < cards.Count; i++)
        {
            cards[i].Left = cards[i].Config.Left = places[i].X;
            cards[i].Top = cards[i].Config.Top = places[i].Y;
        }
        Save();
    }

    private DispatcherTimer? _screenCheck;
    private bool _displayChanged;

    /// <summary>
    /// Ekran ölçüsü değişince (başka bilgisayar, çözünürlük, ölçek) widget'ları yeniden dizer. Kartların
    /// boyu veri gelince büyüdüğü için birkaç saniye beklenir. Aynı ekranda kullanıcının yerleşimi korunur.
    /// </summary>
    public void WatchScreen()
    {
        _screenCheck = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _screenCheck.Tick += (_, _) => CheckScreen();
        _screenCheck.Start();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) =>
            Application.Current?.Dispatcher.BeginInvoke(() => { _displayChanged = true; _screenCheck.Stop(); _screenCheck.Start(); });
    }

    private void CheckScreen()
    {
        _screenCheck!.Stop();
        // Açık pencereler yeni ölçeği her zaman almıyor; yeniden başlatmayı kullanıcı onaylar (aktarım, sayaç kesilmesin).
        if (_displayChanged && Application.Current.Windows.OfType<Window>().Any(DisplayLayout.StaleDpi))
            ToastWindow.Ask("Ekran ölçeği değişti", "Her yere uygulanması için DeskWidgets yeniden başlatılmalı.",
                ("Yeniden başlat", false, () => Restart()));
        _displayChanged = false;
        string screen = FormattableString.Invariant(
            $"{SystemParameters.PrimaryScreenWidth:0}x{SystemParameters.PrimaryScreenHeight:0}");
        if (Settings.LayoutScreen == screen) return;
        // İkinci ekrandaki kartlara dokunulmaz.
        var primary = new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        var windows = _windows.Where(w => w.IsVisible && DisplayLayout.ForWindow(w).Primary).ToList();
        bool first = string.IsNullOrEmpty(Settings.LayoutScreen);
        Settings.LayoutScreen = screen;
        // İlk kez görülen yerleşim düzgünse olduğu gibi kalır.
        if (!first || WidgetLayout.NeedsArrange(primary, windows.Where(w => w.Config.Type != "robot").Select(Box).ToList()))
            ArrangeWindows(windows);
        else Save();
    }

    public void SaveProfile(string name)
    {
        Settings.Profiles[name] = _windows
            .Select(w => new ProfileItem(w.Config.Id, w.Config.Type, w.Config.Left, w.Config.Top, w.Config.Opacity, w.Config.Topmost))
            .ToList();
        Settings.ProfileLooks[name] = new ProfileLook(Settings.Accent, Settings.CardColor, Settings.BarColor, Settings.CardRadius, Settings.FontName);
        Save();
        Changed?.Invoke();
    }

    public void DeleteProfile(string name)
    {
        Settings.Profiles.Remove(name);
        Settings.ProfileLooks.Remove(name);
        Save();
        Changed?.Invoke();
    }

    /// <summary>Kayıtlı düzene geçer. Yalnızca hangi widget'ın nerede olduğu değişir, içerikler korunur.</summary>
    public void ApplyProfile(string name)
    {
        if (!Settings.Profiles.TryGetValue(name, out var items)) return;
        SetHidden(false);
        // Görünümü kaydedilmemiş eski düzenler renklere dokunmaz.
        if (Settings.ProfileLooks.TryGetValue(name, out var look))
            SetTheme(look.Accent, look.CardColor, look.BarColor, look.CardRadius, look.FontName);

        // Düzendeki her kayıt için açık bir pencere eşle: önce aynı widget, sonra aynı tür.
        var free = _windows.ToList();
        var matches = new Dictionary<ProfileItem, WidgetWindow>();
        foreach (var item in items)
            if (free.FirstOrDefault(w => w.Config.Id == item.Id) is { } same && free.Remove(same))
                matches[item] = same;
        foreach (var item in items.Where(i => !matches.ContainsKey(i)))
            if (free.FirstOrDefault(w => w.Config.Type == item.Type) is { } similar && free.Remove(similar))
                matches[item] = similar;

        foreach (var window in free) Remove(window);

        foreach (var item in items)
        {
            if (!matches.TryGetValue(item, out var window))
            {
                var config = Settings.Removed.LastOrDefault(w => w.Id == item.Id)
                             ?? Settings.Removed.LastOrDefault(w => w.Type == item.Type);
                if (config is null) config = new WidgetConfig { Id = item.Id, Type = item.Type };
                else Settings.Removed.Remove(config);

                Settings.Widgets.Add(config);
                var count = _windows.Count;
                config.Left = item.Left;
                config.Top = item.Top;
                Open(config);
                if (_windows.Count == count) continue;
                window = _windows[^1];
            }

            window.Left = window.Config.Left = item.Left;
            window.Top = window.Config.Top = item.Top;
            window.Opacity = window.Config.Opacity = item.Opacity;
            window.Topmost = window.Config.Topmost = item.Topmost;
        }
        Save();
        Changed?.Invoke();
    }

    /// <summary>Sağdan sola, yukarıdan aşağı, başka widget'la çakışmayan ilk yer.</summary>
    private Point FindFreeSpot()
    {
        var area = SystemParameters.WorkArea;
        var taken = _windows.Select(w => new Rect(w.Left, w.Top, w.ActualWidth, w.ActualHeight)).ToList();

        for (double left = area.Right - 380; left >= area.Left; left -= 40)
            for (double top = area.Top + 16; top + 260 <= area.Bottom; top += 40)
            {
                var candidate = new Rect(left, top, 330, 250);
                if (!taken.Any(candidate.IntersectsWith)) return new Point(left, top);
            }

        var offset = 36 * (_windows.Count % 8);
        return new Point(area.Left + 40 + offset, area.Top + 40 + offset);
    }

    /// <summary>Bırakılan widget'ı yakındaki ekran kenarına ya da diğer widget'a hizalar.</summary>
    public void Snap(WidgetWindow window)
    {
        const double distance = 14;
        double margin = WidgetWindow.ShadowMargin * window.Scale;
        var area = DisplayLayout.WorkArea(window);

        // Kartın görünen kenarları (pencerede gölge payı var).
        double width = window.ActualWidth - 2 * margin, height = window.ActualHeight - 2 * margin;
        double x = window.Left + margin, y = window.Top + margin;

        var xs = new List<double> { area.Left + margin, area.Right - margin - width };
        var ys = new List<double> { area.Top + margin, area.Bottom - margin - height };
        var monitor = DisplayLayout.ForWindow(window).DeviceName;
        foreach (var other in _windows.Where(w => w != window && w.IsVisible &&
                     DisplayLayout.ForWindow(w).DeviceName == monitor))
        {
            double left = other.Left + margin, right = other.Left + other.ActualWidth - margin;
            double top = other.Top + margin, bottom = other.Top + other.ActualHeight - margin;
            xs.AddRange(new[] { left, right - width, right + margin, left - margin - width });
            ys.AddRange(new[] { top, bottom - height, bottom + margin, top - margin - height });
        }

        double snappedX = xs.MinBy(v => Math.Abs(v - x)), snappedY = ys.MinBy(v => Math.Abs(v - y));
        if (Math.Abs(snappedX - x) <= distance) window.Left = snappedX - margin;
        if (Math.Abs(snappedY - y) <= distance) window.Top = snappedY - margin;
    }

    public void SetLocked(bool locked)
    {
        Settings.Locked = locked;
        Save();
        Changed?.Invoke();
    }

    public void Save() => _save(Settings);

    public void CloseAll()
    {
        foreach (var window in _windows.ToList())
            window.Close();
        _windows.Clear();
    }
}

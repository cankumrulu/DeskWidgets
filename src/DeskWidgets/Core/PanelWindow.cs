using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DeskWidgets.Tools;

namespace DeskWidgets.Core;

/// <summary>Ana panel: widget'lar, görünüm, düzenler ve genel ayarlar.</summary>
public sealed partial class PanelWindow : Window
{
    private static readonly string[] Tabs = { "Widget'lar", "Görünüm", "Düzenler", "Genel", "Kısayollar" };
    private static readonly string[] TabGlyphs = { "\uF0E2", "\uE790", "\uE81E", "\uE713", "\uE765" };
    private static PanelWindow? _open;

    /// <summary>Dock'un ayarlar penceresi için gösterdiği geçici girdinin kimliği.</summary>
    internal const string DockKey = "deskwidgets.settings";

    /// <summary>Ayarlar penceresi açıldı ya da kapandı.</summary>
    internal static event Action? PresenceChanged;

    /// <summary>Yalnızca ana ayarlar penceresi açıkken (küçültülmüş de olsa) dolu.</summary>
    internal static Docking.RunningApp? DockApp => _open is { IsVisible: true } window
        ? new(DockKey, Environment.ProcessPath ?? "", L.T("DeskWidgets ayarları"), new[] { new System.Windows.Interop.WindowInteropHelper(window).Handle })
        : null;

    internal static void CloseOpen() => _open?.Close();

    private readonly WidgetManager _manager;
    private readonly AppSettings? _appearancePreview;
    internal Grid OnboardingHost { get; } = new();
    private readonly Dictionary<string, FrameworkElement> _appearanceTargets = new();
    private readonly StackPanel _tabBar = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 16, 20, 4) };
    private readonly StackPanel _body = new() { Margin = new Thickness(20, 8, 12, 16) };
    private string _tab = Tabs[0];

    /// <summary>Panel zaten açıksa öne getirir.</summary>
    public static void Open(WidgetManager manager, string? tab = null)
    {
        if (_open is null)
        {
            _open = new PanelWindow(manager);
            _open.Show();
            PresenceChanged?.Invoke();
        }
        if (tab is not null) _open.SelectTab(tab);
        if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
        _open.Activate();
    }

    public PanelWindow(WidgetManager manager) : this(manager, false) { }

    public static void OpenDockSettings(WidgetManager manager)
    {
        Open(manager, "Genel");
        var panel = _open!;
        panel.Dispatcher.BeginInvoke(new Action(() =>
            panel._body.Children.OfType<DockBehaviorView>().FirstOrDefault()?.BringIntoView()));
    }

    internal PanelWindow(WidgetManager manager, bool onboarding)
    {
        _manager = manager;
        if (onboarding)
        {
            var current = manager.Settings;
            _appearancePreview = new AppSettings { Accent = current.Accent, CardColor = current.CardColor,
                BarColor = current.BarColor, CardRadius = current.CardRadius, FontName = current.FontName, Scale = current.Scale };
            _tab = "Görünüm";
            ShowInTaskbar = false;
            Topmost = true;
        }

        Title = L.T("DeskWidgets");
        Width = 660;
        Height = 560;
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");

        var root = new DockPanel();
        DockPanel.SetDock(_tabBar, Dock.Top);
        root.Children.Add(_tabBar);
        root.Children.Add(new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        OnboardingHost.Children.Add(root);
        Content = OnboardingHost;

        SourceInitialized += (_, _) => DarkChrome.Apply(this);
        if (!onboarding) HookShortcutCapture();
        Build();
        if (_appearancePreview is null) _manager.Changed += Build;
        Closed += (_, _) =>
        {
            _manager.Changed -= Build;
            if (_open != this) return;
            _open = null;
            PresenceChanged?.Invoke();
        };
    }

    public void SelectTab(string tab)
    {
        EndCapture();
        _shortcutNote = "";
        _tab = tab;
        Build();
    }

    private void Build()
    {
        _closeColorEditor = null;
        // Açık temada metinler koyu olur; zemin de onunla birlikte açılır.
        Background = ThemeService.Brush(ThemeService.Light ? "#FFF3F3F6" : "#FF17171C");
        Foreground = ThemeService.Ink;
        DarkChrome.Apply(this); // Tema pencere açıkken değişirse başlık çubuğu da değişsin.
        _tabBar.Children.Clear();
        foreach (var tab in _appearancePreview is null ? Tabs : new[] { "Görünüm" })
        {
            var glyph = new TextBlock { Text = TabGlyphs[Array.IndexOf(Tabs, tab)], FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 14, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            var label = new TextBlock { Text = L.T(tab), VerticalAlignment = VerticalAlignment.Center };
            var content = new StackPanel { Orientation = Orientation.Horizontal, Children = { glyph, label } };
            var button = Button(content, () => SelectTab(tab), tab == _tab);
            button.Style = (Style)FindResource("PanelTab");
            System.Windows.Automation.AutomationProperties.SetName(button, L.T(tab));
            button.Uid = tab;
            _tabBar.Children.Add(button);
        }

        _body.Children.Clear();
        _appearanceTargets.Clear();
        switch (_tab)
        {
            case "Görünüm": BuildAppearance(); break;
            case "Düzenler": BuildProfiles(); break;
            case "Genel": BuildGeneral(); break;
            case "Kısayollar": BuildShortcuts(); break;
            default: BuildWidgets(); break;
        }
    }

    private void BuildWidgets()
    {
        var grid = new UniformGrid { Columns = 2 };
        foreach (var descriptor in WidgetRegistry.All)
        {
            var type = descriptor.Type;
            var toggle = Switch(_manager.Has(type), on =>
            {
                if (on) _manager.Add(type);
                else _manager.RemoveAll(type);
            });

            var row = new DockPanel();
            DockPanel.SetDock(toggle, Dock.Right);
            row.Children.Add(toggle);

            bool on = _manager.Has(type);
            var icon = new TextBlock
            {
                Text = descriptor.Icon,
                FontFamily = (FontFamily)FindResource("IconFont"),
                FontSize = 22,
                Width = 34,
                VerticalAlignment = VerticalAlignment.Center,
            };
            icon.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            row.Children.Add(icon);

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            texts.Children.Add(Text(descriptor.DisplayName, 14));
            texts.Children.Add(Text(descriptor.Description, 11, faded: true));
            row.Children.Add(texts);

            var card = Card(row, new Thickness(0, 0, 8, 8), minHeight: 68);
            // Açık widget'lar vurgu renkli çerçeveyle bir bakışta ayrılır.
            if (on) card.SetResourceReference(Border.BorderBrushProperty, "Accent");
            grid.Children.Add(card);
        }
        _body.Children.Add(grid);
        _body.Children.Add(Wrap(Button(L.T("Tümünü otomatik hizala"), _manager.Arrange)));
    }

    private void BuildAppearance()
    {
        var settings = _appearancePreview ?? _manager.Settings;
        if (_appearancePreview is null)
        {
            _body.Children.Add(Heading(L.T("Duvar kâğıdı")));
            _body.Children.Add(Wrap(Button(L.T("Duvar kâğıdı seç  (resim, GIF, video)"), () => WallpaperWindow.Open(_manager))));
        }
        else
        {
            _body.Children.Add(Text(L.T("Deneme görünümü · Ayarların kaydedilmez."), 12, faded: true));
            var sample = Text(L.T("DeskWidgets  ·  Widget önizlemesi"), 14);
            sample.Foreground = ThemeService.IsLight(settings.CardColor) ? ThemeService.Brush("#17171C") : Brushes.White;
            sample.FontFamily = ThemeService.Font(settings.FontName);
            _body.Children.Add(new Border { Child = sample, Background = ThemeService.Brush(settings.CardColor),
                BorderBrush = ThemeService.Brush(settings.Accent), BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(settings.CardRadius), Padding = new Thickness(14),
                Margin = new Thickness(0, 10, 8, 3), Opacity = _previewOpacity,
                LayoutTransform = new ScaleTransform(settings.Scale, settings.Scale) });
        }
        if (_appearancePreview is null) BuildSurfaceOptions(settings);
        AppearanceHeading("Vurgu rengi");
        AddColorRow(ThemeService.Accents, settings.Accent, hex => ApplyAppearance(accent: hex), ColorTarget.Accent);

        AppearanceHeading("Kart zemini");
        AddColorRow(ThemeService.Cards, settings.CardColor, hex => ApplyAppearance(card: hex), ColorTarget.Card);

        AppearanceHeading("Üst çubuk ve Dock zemini");
        var bars = new[] { (L.T("Kartla aynı"), ""), (L.T("Vurgu tonu"), "accent"), (L.T("Siyah"), "#F2050507"), (L.T("Saydam"), "#40000000") };
        var barRow = Wrap(bars.Select(b => (UIElement)Button(b.Item1, () => ApplyAppearance(bar: b.Item2), settings.BarColor == b.Item2)).ToArray());
        bool customBar = bars.All(b => b.Item2 != settings.BarColor);
        AddCustomColor(barRow, customBar ? settings.BarColor : null, ThemeService.BarHex(settings),
            ThemeService.Cards, ColorTarget.Bar, hex => ApplyAppearance(bar: hex));

        AppearanceHeading("Widget köşeleri");
        _body.Children.Add(Wrap(new[] { (L.T("Köşeli"), 4), (L.T("Hafif"), 10), (L.T("Yuvarlak"), 16), (L.T("Çok yuvarlak"), 26) }
            .Select(r => (UIElement)Button(r.Item1, () => ApplyAppearance(radius: r.Item2), settings.CardRadius == r.Item2)).ToArray()));

        AppearanceHeading("Yazı tipi (widget'lar ve üst çubuk)");
        _body.Children.Add(Wrap(ThemeService.Fonts.Select(f =>
        {
            var label = Text(f.Name, 12.5);
            label.FontFamily = ThemeService.Font(f.Hex);
            return (UIElement)Button(label, () => ApplyAppearance(font: f.Hex), settings.FontName == f.Hex);
        }).ToArray()));

        AppearanceHeading("Boyut");
        _body.Children.Add(Wrap(new[] { (L.T("Küçük"), 0.85), (L.T("Normal"), 1.0), (L.T("Büyük"), 1.2), (L.T("Çok büyük"), 1.4) }
            .Select(s => Button(s.Item1, () =>
            {
                if (_appearancePreview is null) _manager.SetScale(s.Item2);
                else { settings.Scale = s.Item2; Build(); }
            }, Math.Abs(settings.Scale - s.Item2) < 0.01))
            .ToArray()));

        AppearanceHeading("Saydamlık (tüm widget'lar)");
        _body.Children.Add(Wrap(new[] { 100, 85, 70, 55 }
            .Select(p => Button($"%{p}", () =>
            {
                if (_appearancePreview is null) _manager.SetOpacityAll(p / 100.0);
                else { _previewOpacity = p / 100.0; Build(); }
            }, _appearancePreview is not null && Math.Abs(_previewOpacity - p / 100.0) < 0.01)).ToArray()));

        if (_appearancePreview is not null) return;
        _body.Children.Add(Heading(L.T("Sıfırla")));
        _body.Children.Add(Wrap(Button(L.T("Görünümü varsayılana döndür"), () =>
        {
            var defaults = new AppSettings();
            _manager.SetTheme(defaults.Accent, defaults.CardColor, defaults.BarColor, defaults.CardRadius, defaults.FontName,
                defaults.ThemeStyle, defaults.ThemeTone, defaults.WallpaperPalette, defaults.CursorLight);
        })));
    }

    private double _previewOpacity = 1;

    private void BuildSurfaceOptions(AppSettings settings)
    {
        AppearanceHeading("Görünüm stili");
        _body.Children.Add(Wrap(new[] { (L.T("Cam"), "glass"), ("Crystal × Obsidian", "crystal-obsidian"), ("Crystal", "crystal"), ("Obsidian", "obsidian"), ("Frost", "frost"), ("Minimal", "minimal"), (L.T("Dinamik"), "dynamic") }
            .Select(s => (UIElement)Button(s.Item1, () => _manager.SetTheme(style: s.Item2), settings.ThemeStyle == s.Item2)).ToArray()));

        AppearanceHeading("Cam tonu");
        _body.Children.Add(Wrap(new[] { (L.T("Kart rengine göre"), ""), (L.T("Koyu"), "dark"), (L.T("Açık", "Theme"), "light"), (L.T("Saydam"), "clear") }
            .Select(t => (UIElement)Button(t.Item1, () => _manager.SetTheme(tone: t.Item2), settings.ThemeTone == t.Item2)).ToArray()));

        AppearanceHeading("Uyarlanan renk ve ışık");
        _body.Children.Add(Wrap(
            Button(L.T("Duvar kâğıdından renk al"), () => _manager.SetTheme(palette: !settings.WallpaperPalette), settings.WallpaperPalette),
            Button(L.T("İmleç ışığı"), () => _manager.SetTheme(cursorLight: !settings.CursorLight), settings.CursorLight)));
        AppearanceHeading("Cam ayarı");
        var shown = ThemeService.Brush(ThemeService.CardHex).Color.A * 100 / 255;
        GlassSlider(L.T("Opaklık"), 35, 100, settings.GlassOpacity > 0 ? settings.GlassOpacity : shown, value => settings.GlassOpacity = value);
        GlassSlider(L.T("Parlaklık"), 0, 200, settings.GlassShine, value => settings.GlassShine = value);
        _body.Children.Add(Wrap(Button(L.T("Temanın değerine dön"), () =>
        {
            settings.GlassOpacity = 0;
            settings.GlassShine = 100;
            _manager.SetTheme();
        })));
        _body.Children.Add(Text(L.T("Seçtiğin renkler silinmez. Bir vurgu ya da kart rengine tıklayınca otomatik renk kapanır. Minimal stilde ve Windows animasyonları kapalıyken imleç ışığı görünmez."), 12, faded: true));
    }

    /// <summary>Sürüklerken görünüm anında değişir; ayar fare ya da tuş bırakılınca kaydedilir.</summary>
    private void GlassSlider(string label, int minimum, int maximum, int value, Action<int> set)
    {
        var number = new TextBlock { Text = $"%{value}", Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var slider = new Slider { Minimum = minimum, Maximum = maximum, Value = value, Width = 260, VerticalAlignment = VerticalAlignment.Center,
            IsMoveToPointEnabled = true, SmallChange = 5, Style = (Style)Application.Current.FindResource("FlatSlider") };
        slider.ValueChanged += (_, e) =>
        {
            set((int)Math.Round(e.NewValue));
            number.Text = $"%{(int)Math.Round(e.NewValue)}";
            ThemeService.Apply(_manager.Settings);
        };
        slider.PreviewMouseLeftButtonUp += (_, _) => _manager.Save();
        slider.KeyUp += (_, _) => _manager.Save();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        row.Children.Add(new TextBlock { Text = label, Width = 90, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(slider);
        row.Children.Add(number);
        _body.Children.Add(row);
    }

    private void AppearanceHeading(string name)
    {
        var heading = Heading(name);
        _appearanceTargets[name] = heading;
        _body.Children.Add(heading);
    }

    internal FrameworkElement? FindAppearanceTarget(string name) => _appearanceTargets.GetValueOrDefault(name);

    private void ApplyAppearance(string? accent = null, string? card = null, string? bar = null,
        int? radius = null, string? font = null)
    {
        if (_appearancePreview is not { } preview)
        {
            _manager.SetTheme(accent, card, bar, radius, font);
            return;
        }
        preview.Accent = accent ?? preview.Accent;
        preview.CardColor = card ?? preview.CardColor;
        preview.BarColor = bar ?? preview.BarColor;
        preview.CardRadius = radius ?? preview.CardRadius;
        preview.FontName = font ?? preview.FontName;
        Resources["Accent"] = ThemeService.Brush(preview.Accent);
        Build();
    }

    private void AddColorRow(ThemeColor[] colors, string current, Action<string> pick, ColorTarget target)
    {
        var row = new WrapPanel();
        foreach (var color in colors)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(Swatch(color.Hex));
            content.Children.Add(Text(color.Name, 12));
            row.Children.Add(Button(content, () => pick(color.Hex), current == color.Hex));
        }
        bool custom = colors.All(c => c.Hex != current);
        AddCustomColor(row, custom ? current : null, current, colors, target, pick);
    }

    private void BuildProfiles()
    {
        _body.Children.Add(Heading(L.T("Uygulama çalışma alanları")));
        _body.Children.Add(Text(L.T("Uygulama pencerelerinin ekranını, konumunu ve boyutunu kaydet; tek seferde geri yükle."), 12, faded: true));
        _body.Children.Add(Wrap(Button(L.T("Çalışma alanlarını yönet"), () => WorkspaceWindow.Open(_manager))));
        _body.Children.Add(Text(L.T("Widget'ları istediğin gibi yerleştir, sonra düzeni adıyla kaydet. ") +
                                L.T("Renkler ve yazı tipi de kaydedilir. Tek tıkla (buradan ya da tepsi menüsünden) o düzene geç. Not ve liste içerikleri değişmez."), 12, faded: true));

        _body.Children.Add(Heading(L.T("Şu anki düzeni kaydet")));
        _body.Children.Add(Wrap(new[] { "Çalışma", "Oyun", "Sade" }
            .Select(name => Button(L.F($"“{name}” olarak"), () => SaveProfile(name)))
            .Append(Button(L.T("Başka ad…"), () =>
            {
                var name = InputDialog.Show(this, L.T("Yeni düzen"), L.T("Düzenin adı:"), "")?.Trim();
                if (!string.IsNullOrEmpty(name)) SaveProfile(name);
            })).ToArray()));

        if (_manager.Settings.Profiles.Count == 0) return;
        _body.Children.Add(Heading(L.T("Kayıtlı düzenler")));
        foreach (var (name, items) in _manager.Settings.Profiles)
        {
            var row = new DockPanel();
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            actions.Children.Add(Button(L.T("Uygula"), () => _manager.ApplyProfile(name)));
            actions.Children.Add(Button(L.T("Sil"), () => _manager.DeleteProfile(name)));
            foreach (FrameworkElement button in actions.Children) button.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(actions, Dock.Right);
            row.Children.Add(actions);

            var names = items.Select(i => WidgetRegistry.Find(i.Type)?.DisplayName ?? i.Type);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(Text(name, 14));
            texts.Children.Add(Text(items.Count == 0 ? L.T("Boş masaüstü") : string.Join(", ", names), 11, faded: true));
            row.Children.Add(texts);
            _body.Children.Add(Card(row, new Thickness(0, 0, 8, 8)));
        }
    }

    private void SaveProfile(string name)
    {
        if (_manager.Settings.Profiles.ContainsKey(name) &&
            !Dialogs.Confirm(this, L.T("Düzen"), L.F($"“{name}” düzeninin üzerine yazılsın mı?"), L.T("Üzerine yaz"))) return;
        _manager.SaveProfile(name);
    }

    private void BuildGeneral()
    {
        _body.Children.Add(Heading(L.T("Arayüz dili / Interface language")));
        string selectedLanguage = Localization.Normalize(_manager.Settings.Language);
        var language = new WrapPanel();
        void SelectLanguage(string value)
        {
            selectedLanguage = value;
            foreach (Button choice in language.Children) choice.Tag = choice.Uid == value ? "selected" : null;
        }
        var turkish = Button(L.T("Türkçe"), () => SelectLanguage("tr"), selectedLanguage == "tr"); turkish.Uid = "tr";
        var english = Button(L.T("English"), () => SelectLanguage("en"), selectedLanguage == "en"); english.Uid = "en";
        language.Children.Add(turkish); language.Children.Add(english);
        _body.Children.Add(language);
        _body.Children.Add(Text(L.T("Dil değişikliği tüm pencerelere yeniden başlatıldığında uygulanır. Notların, komutların ve dosyaların değişmez."), 12, faded: true));
        _body.Children.Add(Wrap(Button(L.T("Dili uygula ve yeniden başlat"), () =>
        {
            _manager.Settings.Language = selectedLanguage;
            _manager.Save();
            OnboardingService.TryClose();
            _manager.Restart();
        })));
        _body.Children.Add(Option(L.T("Düşük bellekli arayüz"),
            L.T("Arayüzü işlemciyle çizer. RAM kullanımı düşebilir, işlemci yükü artabilir. Yeniden başlatınca uygulanır."),
            _manager.Settings.LowMemoryUi, on=>{ _manager.Settings.LowMemoryUi=on; _manager.Save(); }));
        _body.Children.Add(Heading(L.T("Ayar yedekleri")));
        _body.Children.Add(Text(L.T("Dock, widget, görünüm ve kısayollarını dışa aktar; otomatik yedeklerden geri yükle. Kişisel içerikleri sen seçersin."), 12, faded: true));
        _body.Children.Add(Wrap(Button(L.T("Yedekleme ve geri yükleme"), () => new SettingsBackupWindow(_manager) { Owner = this }.ShowDialog())));
        _body.Children.Add(Option(L.T("Üst çubuk"), L.T("Ekranın üstünde menü, açık uygulama, müzik, sistem durumu ve saat."),
            _manager.Settings.TopBar, _manager.SetTopBar));
        if (_manager.Settings.TopBar)
        {
            AddMonitorChoice(L.T("Üst çubuğun ekranı"), _manager.Settings.TopBarMonitor, value => _manager.SetMonitor(value, dock: false));
            _body.Children.Add(Heading(L.T("Üst çubukta göster")));
            ActivityEditor();
            BarEditor();
            _body.Children.Add(Heading(L.T("Davranış")));
        }
        _body.Children.Add(Option(L.T("Dock"), L.T("Altta uygulama simgeleri. Sağ tık: sabitle, çıkar, taşı. Dosya sürükleyip bırakabilirsin."),
            _manager.Settings.Dock, _manager.SetDock));
        if (_manager.Settings.Dock)
            AddMonitorChoice(L.T("Dock’un ekranı"), _manager.Settings.DockMonitor, value => _manager.SetMonitor(value, dock: true));
        _body.Children.Add(Option(L.T("Dock'u otomatik gizle"), L.T("Pencere üstüne gelince çekilir; ekranın alt kenarına gidince çıkar."),
            _manager.Settings.DockAutoHide, on => { _manager.Settings.DockAutoHide = on; _manager.UpdateDockBehavior(); }));
        if (_manager.Settings.Dock)
        {
            _body.Children.Add(Heading(L.T("Dock davranışı")));
            _body.Children.Add(new DockBehaviorView(_manager.Settings, _manager.UpdateDockBehavior));
        }
        _body.Children.Add(Option(L.T("Windows görev çubuğunu gizle"), L.T("Yerini Dock alır. Başlat için Windows tuşu. Uygulamadan çıkınca geri gelir."),
            _manager.Settings.HideTaskbar, _manager.SetHideTaskbar));
        _body.Children.Add(Option(L.T("Windows tuşu Başlat panelini açsın"), L.F($"Windows menüsü yerine DeskWidgets paneli{Shortcuts.Inline(Shortcuts.Start)}. Windows menüsü için Ctrl+Esc."),
            _manager.Settings.StartWinKey, _manager.SetStartWinKey));
        _body.Children.Add(Option(L.T("Pano geçmişi"), L.F($"Metin, bağlantı ve resimler{Shortcuts.Inline(Shortcuts.Clipboard)}. Varsayılan yalnızca bellekte; gizlilik ve kalıcı sabitleme isteğe bağlı."),
            _manager.Settings.ClipboardHistory, on =>
            {
                if (_manager.ClipboardHistory is { } history) history.SetEnabled(on);
                else { _manager.Settings.ClipboardHistory = on; _manager.Save(); }
            }));
        _body.Children.Add(Wrap(Button(L.T("Pano gizliliği ve saklama sınırları"), () =>
        { if (_manager.ClipboardHistory is { } history) ClipboardSettingsWindow.Open(history); })));
        _body.Children.Add(Option(L.T("Tam ekranda gizle"), L.T("Oyun, film ya da sunum tam ekrandayken widget'lar kaybolur."),
            _manager.Settings.HideOnFullscreen, _manager.SetHideOnFullscreen));
        _body.Children.Add(Option(L.T("Konumları kilitle"), L.T("Widget'lar yanlışlıkla sürüklenmez."),
            _manager.Settings.Locked, _manager.SetLocked));
        _body.Children.Add(Option(L.T("Windows ile başlat"), L.T("Bilgisayar açılınca DeskWidgets de açılır."),
            StartupHelper.IsEnabled, StartupHelper.SetEnabled));

        _body.Children.Add(Option(L.T("Gezgin'in \"Gönder\" menüsünde telefon"), L.T("Dosyaya sağ tık → Gönder → DeskWidgets QR. Birden çok dosya tek ZIP olur."),
            DeskWidgets.Tools.PhoneShare.InExplorerMenu, DeskWidgets.Tools.PhoneShare.SetExplorerMenu));

        var settings = _manager.Settings;
        _body.Children.Add(Option(L.T("Space ile önizleme"), L.T("Gezgin'de ya da masaüstünde dosya seçiliyken Space içine bakar."),
            settings.SpacePreview, on => { settings.SpacePreview = on; _manager.Save(); }));
        _body.Children.Add(Option(L.T("Ekran süresini kaydet"), L.T("Yalnızca program adı ve süre; veri bu bilgisayarda kalır."),
            settings.ScreenTimeEnabled, on => { settings.ScreenTimeEnabled = on; _manager.Save(); }));
        _body.Children.Add(Option(L.T("Takvim bildirimleri"), L.T("Etkinlikten 10 dakika önce haber ver."),
            settings.CalendarAlerts, on => { settings.CalendarAlerts = on; _manager.Save(); }));

        _body.Children.Add(Heading(L.T("İndirici")));
        _body.Children.Add(Option(L.T("Tarayıcıda \"İndir\" düğmesi"), L.T("Video açıkken tarayıcı penceresinin köşesinde yüzen düğme."),
            settings.DownloadButton, on => { settings.DownloadButton = on; _manager.Save(); }));
        _body.Children.Add(Option(L.T("Altyazıyı da indir"), L.T("Varsa Türkçe ve İngilizce altyazı videoya gömülür."),
            settings.DownloadSubtitles, on => { settings.DownloadSubtitles = on; _manager.Save(); }));
        _body.Children.Add(Wrap(Button(L.T("İndirici'yi aç  (biçim ve klasör)"), () => DownloadWindow.Open(_manager))));

        _body.Children.Add(Heading(L.T("Uyarılar")));
        _body.Children.Add(Option(L.T("Mola hatırlat"), L.F($"Bilgisayar başında her {AssistantService.BreakMinutes} dakikada bir."),
            settings.BreakReminder, on => { settings.BreakReminder = on; _manager.Save(); }));
        _body.Children.Add(Option(L.T("Su içmeyi hatırlat"), L.F($"Her {AssistantService.WaterMinutes} dakikada bir."),
            settings.WaterReminder, on => { settings.WaterReminder = on; _manager.Save(); }));
        _body.Children.Add(Option(L.T("Pil uyarısı"), L.T("Pil %20'nin altına inince bildir."),
            settings.BatteryWarning, on => { settings.BatteryWarning = on; _manager.Save(); }));
        _body.Children.Add(Option(L.T("Aygıt pili uyarıları"), L.T("Bağlı cihazların pilini beş dakikada bir kontrol et."),
            settings.PeripheralAlerts, on=>{settings.PeripheralAlerts=on; _manager.Save();}));
        _body.Children.Add(Option(L.T("Kulaklık ayrıntıları"), L.T("Bağlı Galaxy Buds ve AirPods için ek pil bilgisi ara."),
            settings.EarbudScan, on=>{settings.EarbudScan=on; _manager.Save();}));
        _body.Children.Add(Wrap(Button(L.T("Cihazlar ve pil"),()=>OpenBatteries())));

        _body.Children.Add(Heading(L.T("Kısayollar ve ipuçları")));
        _body.Children.Add(Text(L.T("Sağ tık  ·  widget'a özel ayarlar\n") +
                                L.T("Sürükle bırak  ·  kenarlara ve diğer widget'lara yapışır\n") +
                                L.T("Müzik widget'ında fare tekerleği  ·  ses ayarı"), 12, faded: true));
        _body.Children.Add(Wrap(Button(L.T("Kısayolları değiştir"), () => SelectTab("Kısayollar"))));
        _body.Children.Add(Wrap(Button(L.T("Hoş geldin turunu aç"), OnboardingService.Start)));
    }

    private void AddMonitorChoice(string title, string current, Action<string> select)
    {
        _body.Children.Add(Heading(title));
        var row = Wrap(Button(L.T("Ana ekranı izle"), () => select(""), current.Length == 0));
        var screens = System.Windows.Forms.Screen.AllScreens;
        for (int index = 0; index < screens.Length; index++)
        {
            var screen = screens[index];
            string label = L.F($"Ekran {index + 1} · {screen.Bounds.Width} × {screen.Bounds.Height}") + (screen.Primary ? L.T(" · Ana") : "");
            row.Children.Add(Button(label, () => select(screen.DeviceName),
                current.Equals(screen.DeviceName, StringComparison.OrdinalIgnoreCase)));
        }
        _body.Children.Add(row);
        if (current.Length > 0 && !screens.Any(screen => screen.DeviceName.Equals(current, StringComparison.OrdinalIgnoreCase)))
            _body.Children.Add(Text(L.T("Seçili ekran bağlı değil. Şimdilik ana ekran kullanılıyor."), 12, faded: true));
    }

    private Border Option(string title, string description, bool value, Action<bool> changed)
    {
        var row = new DockPanel();
        var toggle = Switch(value, changed);
        DockPanel.SetDock(toggle, Dock.Right);
        row.Children.Add(toggle);
        var texts = new StackPanel();
        texts.Children.Add(Text(title, 14));
        texts.Children.Add(Text(description, 11, faded: true));
        row.Children.Add(texts);
        return Card(row, new Thickness(0, 0, 8, 8));
    }

    private CheckBox Switch(bool value, Action<bool> changed)
    {
        var box = new CheckBox
        {
            Style = (Style)FindResource("ToggleSwitch"),
            IsChecked = value,
            VerticalAlignment = VerticalAlignment.Center,
        };
        box.Click += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    private Button Button(object content, Action? click, bool selected = false)
    {
        var button = new Button
        {
            Style = (Style)FindResource("PanelButton"),
            Content = content,
            Tag = selected ? "selected" : null,
        };
        if (click is not null) button.Click += (_, _) => click();
        return button;
    }

    private static WrapPanel Wrap(params UIElement[] children)
    {
        var panel = new WrapPanel();
        foreach (var child in children) panel.Children.Add(child);
        return panel;
    }

    private static Border Card(UIElement child, Thickness margin, double minHeight = 0) => new()
    {
        Background = ThemeService.Tone("#12FFFFFF"),
        BorderBrush = ThemeService.Tone("#14FFFFFF"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(14),
        Padding = new Thickness(12, 10, 12, 10),
        Margin = margin,
        MinHeight = minHeight,
        Child = child,
    };

    private static System.Windows.Shapes.Ellipse Swatch(string hex) => new()
    {
        Width = 14,
        Height = 14,
        Margin = new Thickness(0, 0, 8, 0),
        Fill = ThemeService.Brush(hex),
        Stroke = ThemeService.Tone("#60FFFFFF"),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static TextBlock Heading(string text) =>
        new() { Text = Localization.T(text), FontSize = 14.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 16, 0, 8) };

    private static TextBlock Text(string text, double size, bool faded = false) =>
        new() { Text = Localization.T(text), FontSize = size, Opacity = faded ? 0.65 : 1, TextWrapping = TextWrapping.Wrap };
}

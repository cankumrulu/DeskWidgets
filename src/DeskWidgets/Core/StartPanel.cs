using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Docking;
using DeskWidgets.Tools;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

/// <summary>
/// Başlat paneli (Ctrl+Alt+B, istenirse Windows tuşu): arama, sabitlenenler, sık kullanılanlar, tüm uygulamalar,
/// günün ajandası ve güç düğmeleri. Dışarı tıklanınca ya da Esc ile kapanır.
/// </summary>
public sealed partial class StartPanel : Window
{
    private static CultureInfo Tr => L.Culture;

    /// <summary>"Sık kullanılanlar"da anlamı olmayan Windows parçaları.</summary>
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "deskwidgets", "shellexperiencehost", "startmenuexperiencehost", "searchhost", "searchapp", "lockapp",
        "applicationframehost", "textinputhost", "dllhost", "conhost", "werfault", "openwith", "smartscreen", "systemsettingsbroker", "steamwebhelper", "livecaptions", "shellhost", "logonui", "consent", "rundll32", "dwm",
    };

    /// <summary>Üzerine gelince hafifçe aydınlanan, içeriği kendi yazı tipiyle gösteren düz düğme.</summary>
    private static readonly Style FlatStyle = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
            <Setter Property="Foreground" Value="{DynamicResource TextPrimary}" />
            <Setter Property="Background" Value="Transparent" />
            <Setter Property="Cursor" Value="Hand" />
            <Setter Property="FocusVisualStyle" Value="{x:Null}" />
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <Border x:Name="Bd" Background="{TemplateBinding Background}" CornerRadius="12" Padding="{TemplateBinding Padding}" BorderThickness="1" BorderBrush="Transparent">
                            <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center" />
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsKeyboardFocused" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Ink33}" />
                            </Trigger>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="{DynamicResource Ink1F}" />
                                <Setter TargetName="Bd" Property="BorderBrush" Value="{DynamicResource GlassRim}" />
                            </Trigger>
                            <Trigger Property="IsPressed" Value="True">
                                <Setter TargetName="Bd" Property="Opacity" Value="0.7" />
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
        """);

    private static readonly Style BareTextBox = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="TextBox">
            <Setter Property="Foreground" Value="{DynamicResource TextPrimary}" />
            <Setter Property="CaretBrush" Value="{DynamicResource TextPrimary}" />
            <Setter Property="VerticalContentAlignment" Value="Center" />
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="TextBox">
                        <ScrollViewer x:Name="PART_ContentHost" VerticalAlignment="Center" />
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
        """);

    /// <summary>İnce, oksuz kaydırma çubuğu.</summary>
    private static readonly Style SlimScrollBar = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
            <Setter Property="Width" Value="6" />
            <Setter Property="MinWidth" Value="6" />
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="ScrollBar">
                        <Track x:Name="PART_Track" IsDirectionReversed="True">
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType="Thumb">
                                            <Border Background="{DynamicResource Ink33}" CornerRadius="2" Margin="2,0,0,0" />
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                        </Track>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
            <Style.Triggers>
                <!-- Fare kaydırma alanında değilken çubuk gizlenir -->
                <DataTrigger Binding="{Binding IsMouseOver, RelativeSource={RelativeSource AncestorType=ScrollViewer}}" Value="False">
                    <Setter Property="Opacity" Value="0" />
                </DataTrigger>
            </Style.Triggers>
        </Style>
        """);

    private static StartPanel? _open;
    private static WidgetManager? _manager;
    private static CommandEngine? _engine;

    private readonly TextBox _search;
    private readonly Border _body = new() { Margin = new Thickness(20, 16, 20, 12) };
    private readonly List<(Button Row, Action Run)> _results = new();
    private IReadOnlyList<InstalledApp> _apps = Array.Empty<InstalledApp>();
    private int _selected;
    private bool _allApps, _closing, _picking, _customizing;
    private Border _card = null!;
    private readonly Border _footer = new();
    private readonly List<string?> _targets = new();
    private IReadOnlyList<string> _recent = Array.Empty<string>();
    private Point _pressed;
    private UIElement? _first;
    private readonly Grid _shadow = new() { IsHitTestVisible = false };
    private static IReadOnlyList<InstalledApp> _lastApps = Array.Empty<InstalledApp>();
    private static IReadOnlyList<string> _lastRecent = Array.Empty<string>();
    private const string PinFormat = "DeskWidgets.StartPin";

    public static void Configure(WidgetManager manager, CommandEngine engine)
    {
        if (_manager != null) _manager.Changed -= InvalidateReady;
        _manager = manager;
        _engine = engine;
        manager.Changed += InvalidateReady;
        InvalidateReady();
    }

    private static StartPanel? _ready;
    private static bool _queued;
    private readonly DateTime _created = DateTime.Now;
    private readonly Size _desktop = new(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);

    private static void InvalidateReady()
    {
        var old = _ready;
        _ready = null;
        old?.Close();
        Prepare();
    }

    private static void Prepare()
    {
        if (_queued || _open != null || Application.Current is not { } app || app.Dispatcher.HasShutdownStarted) return;
        _queued = true;
        app.Dispatcher.InvokeAsync(() =>
        {
            _queued = false;
            if (_open != null || _ready != null || app.Dispatcher.HasShutdownStarted) return;
            StartPanel? panel = null;
            try
            {
                panel = new StartPanel();
                // Prepare templates and layout without retaining a hidden layered HWND.
                if (panel.Content is FrameworkElement content)
                {
                    var size = new Size(panel.Width, panel.Height);
                    content.Measure(size);
                    content.Arrange(new Rect(size));
                }
                _ready = panel;
            }
            catch (Exception ex)
            {
                panel?.Close();
                Logger.Error("Başlat ön hazırlığı", ex);
            }
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    public static void Toggle()
    {
        if (_manager is null) return;
        if (_open is not null)
        {
            _open.Dismiss();
            return;
        }
        var panel = _ready;
        _ready = null;
        if (panel != null && (panel._created.Date != DateTime.Today ||
            panel._desktop != new Size(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight)))
        {
            panel.Close();
            panel = null;
        }
        _open = panel ??= new StartPanel();
        if (Look.Glass != 0) panel.LoadBackdrop();
        panel.Refresh();
        panel._greeting.Text = L.F($"{Greeting(DateTime.Now.Hour)}, {Environment.UserName}");
        panel.Show();
        panel.Activate();
        SetForegroundWindow(new WindowInteropHelper(panel).Handle);
        panel._search.Focus();
        panel.LoadLive();
    }

    /// <summary>Dosya dizini panel açılınca kurulur; hazır olduğunda yazılmış arama yenilenir.</summary>
    private async void IndexFiles()
    {
        await FileIndex.GetAsync();
        if (!_closing && _search.Text.Length > 0) Render();
    }

    private StartPanel()
    {
        _apps = _lastApps;
        _recent = _lastRecent;
        WindowStyle = WindowStyle.None;
        UseLayoutRounding = true; // İkonlar tam piksele otursun.
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        Title = L.T("DeskWidgets Başlat");
        WindowStartupLocation = WindowStartupLocation.Manual;

        Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), SlimScrollBar);
        _search = new TextBox { Style = BareTextBox, FontSize = 15, MaxLength = 200 };
        var placeholder = new TextBlock { Text = L.T("Uygulama, dosya ara ya da hesap yap…"), Opacity = 0.45, FontSize = 13.5, Margin = new Thickness(2, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var input = new Grid();
        input.Children.Add(_search);
        input.Children.Add(placeholder);
        var glass = Glyph("\uE721", 15);
        glass.Opacity = 0.55;
        glass.Margin = new Thickness(0, 0, 12, 0);
        var line = new DockPanel();
        DockPanel.SetDock(glass, Dock.Left);
        line.Children.Add(glass);
        line.Children.Add(input);
        var searchBox = new Border
        {
            Child = line, Height = 44, Padding = new Thickness(18, 0, 16, 0), CornerRadius = new CornerRadius(22),
            Background = ThemeService.Tone("#390B1222"), BorderBrush = (Brush)FindResource("GlassRim"), BorderThickness = new Thickness(1),
        };
        // Yazarken çerçeve vurgu rengine döner.
        _search.GotKeyboardFocus += (_, _) => searchBox.SetResourceReference(Border.BorderBrushProperty, "Accent");
        _search.LostKeyboardFocus += (_, _) => searchBox.SetResourceReference(Border.BorderBrushProperty, "GlassRim");

        var head = new DockPanel { Margin = new Thickness(24, 16, 24, 14) };
        DockPanel.SetDock(_clock, Dock.Right);
        head.Children.Add(_clock);
        var hello = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        hello.Children.Add(_greeting);
        hello.Children.Add(new TextBlock { Text = DateTime.Now.ToString("d MMMM, dddd", Tr), FontSize = 12.5, Opacity = 0.6, Margin = new Thickness(0, 2, 0, 0) });
        head.Children.Add(hello);
        searchBox.Margin = new Thickness(20, 0, 20, 0);

        var root = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        DockPanel.SetDock(searchBox, Dock.Top);
        root.Children.Add(searchBox);
        DockPanel.SetDock(_footer, Dock.Bottom);
        root.Children.Add(_footer);
        root.Children.Add(_body);

        var layers = new Grid();
        layers.Children.Add(_backdrop);
        layers.Children.Add(_tint);
        layers.Children.Add(root);
        var card = _card = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Padding = new Thickness(0), Background = Brushes.Transparent, Child = layers };
        // Kartın DropShadowEffect'i her karede tüm paneli yeniden bulanıklaştırır (yazılım çiziminde çok ağır).
        card.Effect = null;
        card.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        card.BorderThickness = new Thickness(1);
        var frame = new Grid();
        frame.Children.Add(_shadow);
        frame.Children.Add(card);
        ApplyLook();

        Content = frame;

        _search.TextChanged += (_, _) =>
        {
            _chosen = null;
            placeholder.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Render();
        };
        PreviewKeyDown += OnKey;
        PreviewTextInput += TypeToSearch;
        // Dosya seçme penceresi açıkken panel kapanmasın.
        Deactivated += (_, _) => { if (!_picking) Dismiss(); };
        Closed += (_, _) =>
        {
            if (_open == this) _open = null;
        };
        Render();
    }

    private async void LoadLive()
    {
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        if (_closing) return;
        StartLive();
        IndexFiles();
        var recent = RecentFiles.GetAsync(12);
        _ = StartMediaAsync();
        var apps = await AppIndex.GetAsync();
        var files = await recent;
        // Önceki açılıştan kalan liste aynıysa panel ikinci kez kurulmaz.
        bool same = ReferenceEquals(apps, _lastApps) && files.SequenceEqual(_recent);
        _apps = _lastApps = apps;
        _recent = _lastRecent = files;
        if (!_closing && !same) Render();
    }

    private void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        if (_open == this) _open = null;
        Close();
        Prepare();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when _search.Text.Length > 0: _search.Clear(); break;
            case Key.Escape when _customizing: _customizing = false; Render(); break;
            case Key.Escape when _group is not null: _group = null; Render(); break;
            case Key.Escape when _category is not null: _category = null; Render(); break;
            case Key.Escape: Dismiss(); break;
            case Key.Down when _results.Count > 0: Select(_selected + 1); _chosen = KeyOf(_selected); break;
            case Key.Up when _results.Count > 0: Select(_selected - 1); _chosen = KeyOf(_selected); break;
            // Ctrl+Shift+Enter seçili programı yönetici olarak açar.
            case Key.Enter when _results.Count > 0 && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)
                    && _targets[_selected] is { } id && TargetOf(id) is { } target && Runnable(target):
                Run(() => Start(target, elevated: true));
                break;
            case Key.Enter when _results.Count > 0: Run(_results[_selected].Run); break;
            // Aramadan aşağı okla karolara geçilir.
            case Key.Down when _search.IsKeyboardFocused:
                // Başlıktaki bağlantılar değil, ilk karo ya da satır seçilir.
                if (_first is not null) _first.Focus();
                else _body.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
                break;
            default: return;
        }
        e.Handled = true;
    }

    private void Run(Action action)
    {
        Dismiss();
        action();
    }

    // ---- Gövde ----

    private void Render()
    {
        _results.Clear();
        _targets.Clear();
        _selected = 0;
        _first = null;
        if (_search.Text.Trim().Length > 0)
        {
            _body.Child = Results();
            return;
        }

        if (_customizing)
        {
            _body.Child = Customize();
            return;
        }

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        var opened = _group is null ? null : Pins().FirstOrDefault(p => p.Id == _group);
        _lazy.Clear();
        columns.Children.Add(_allApps ? AllApps() : opened?.Children is not null ? GroupView(opened)
            : _category is not null ? CategoryView(_category) : Home());
        if (Side() is { } right)
        {
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SideWidth) });
            Grid.SetColumn(right, 1);
            columns.Children.Add(right);
        }
        _body.Child = columns;
    }

    // ---- Görünüm ----

    private static StartLook Look => _manager!.Settings.StartLook;

    /// <summary>Boyut, konum ve zemini ayarlardan uygular.</summary>
    private void ApplyLook()
    {
        var look = Look;
        var (width, height) = look.Size switch { 0 => (700.0, 600.0), 2 => (1080.0, 800.0), _ => (920.0, 724.0) };
        Width = Math.Min(width, SystemParameters.PrimaryScreenWidth - 24);
        Height = Math.Min(height, SystemParameters.PrimaryScreenHeight - 116);
        Left = look.Left ? 12 : (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = Math.Max(30, SystemParameters.PrimaryScreenHeight - Height - 86);

        var color = ThemeService.Tone(look.Background switch
        {
            "card" => ThemeService.CardHex,
            "accent" => ThemeService.BarHex(new AppSettings { Accent = ThemeService.AccentHex, BarColor = "accent" }),
            "night" => "#142038",
            "violet" => "#261A38",
            "forest" => "#14281F",
            // Hazır cam temalarda panel de temanın zeminini alır.
            _ => ThemeService.SurfaceStyle is "crystal-obsidian" or "crystal" or "obsidian" or "frost" ? ThemeService.CardHex : "#1A1A20",
        }).Color;
        color.A = look.Glass switch { 1 => 0xDA, 2 => 0xA6, _ => 0xFF };
        // Açık temada ince cam, koyu duvar kâğıdı üstünde grileşip yazıları boğuyor.
        if (ThemeService.Light) color.A = Math.Max(color.A, (byte)0xE8);
        // Üstten alta hafif bir ışık geçişi düz zemini derinleştirir.
        _tint.Background = Glass.Surface(color, ThemeService.SurfaceStyle, ThemeService.Brush(ThemeService.AccentHex).Color);
        _card.CornerRadius = new CornerRadius(look.Corners switch { 0 => 8, 2 => 34, _ => 26 });
        _greeting.Text = L.F($"{Greeting(DateTime.Now.Hour)}, {Environment.UserName}");
        _greeting.Visibility = look.Greeting ? Visibility.Visible : Visibility.Collapsed;
        _clock.Visibility = look.Clock ? Visibility.Visible : Visibility.Collapsed;
        PlaceBackdrop();
        ClipCard();
        DrawShadow();
        _footer.Child = Footer();
    }

    /// <summary>Zemin görüntüsünü kartın yuvarlak köşelerine göre kırpar.</summary>
    private void ClipCard()
    {
        if (_card.Child is not Grid layers) return;
        double radius = _card.CornerRadius.TopLeft;
        layers.Clip = new RectangleGeometry(new Rect(0, 0, Math.Max(0, Width - 26), Math.Max(0, Height - 26)), radius - 1, radius - 1);
    }

    /// <summary>Gölge, iç içe soluk çerçevelerle bir kez çizilir; bulanıklık hesaplanmaz.</summary>
    private void DrawShadow()
    {
        _shadow.Children.Clear();
        for (int i = 1; i <= 10; i++)
        {
            double fade = 1 - (i - 1) / 10.0;
            _shadow.Children.Add(new Border
            {
                Margin = new Thickness(12 - i, 14 - i, 12 - i, 10 - i),
                CornerRadius = new CornerRadius(_card.CornerRadius.TopLeft + i),
                BorderThickness = new Thickness(1.2),
                BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(52 * fade * fade), 0, 0, 0)),
            });
        }
    }

    private void SetLook(Action<StartLook> change)
    {
        change(Look);
        _manager!.Save();
        ApplyLook();
        Render();
    }

    private FrameworkElement Customize()
    {
        var look = Look;
        var panel = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var done = Small(L.T("Bitti"), () => { _customizing = false; Render(); });
        DockPanel.SetDock(done, Dock.Right);
        header.Children.Add(done);
        var reset = Small(L.T("Varsayılana dön"), () =>
        {
            _manager!.Settings.StartLook = new StartLook();
            SetLook(_ => { });
        });
        reset.Margin = new Thickness(0, 0, 6, 0);
        DockPanel.SetDock(reset, Dock.Right);
        header.Children.Add(reset);
        header.Children.Add(Heading(L.T("Başlat panelini özelleştir")));
        panel.Children.Add(header);

        // Başlık kendi sütununda satır kırar; düğmeler sığmayınca başlığın altına değil kendi sütununda alta geçer.
        WrapPanel Line(string title)
        {
            var line = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.Children.Add(new TextBlock { Text = title, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 12, 4), VerticalAlignment = VerticalAlignment.Center });
            var chips = new WrapPanel();
            Grid.SetColumn(chips, 1);
            line.Children.Add(chips);
            panel.Children.Add(line);
            return chips;
        }

        void Choice(string title, int current, string[] names, Action<StartLook, int> set)
        {
            var row = Line(title);
            for (int i = 0; i < names.Length; i++)
            {
                int value = i;
                var chip = Small(L.T(names[i]), () => SetLook(l => set(l, value)));
                chip.Margin = new Thickness(0, 0, 6, 4);
                chip.Tag = i == current ? "selected" : null;
                row.Children.Add(chip);
            }
        }

        Choice(L.T("Panel boyutu"), look.Size, new[] { "Küçük", "Orta", "Büyük" }, (l, v) => l.Size = v);
        Choice(L.T("Simge boyutu"), look.Icons, new[] { "Küçük", "Orta", "Büyük" }, (l, v) => l.Icons = v);
        Choice(L.T("Konum"), look.Left ? 1 : 0, new[] { "Ortada", "Solda" }, (l, v) => l.Left = v == 1);
        var backgrounds = new[] { "", "card", "accent", "night", "violet", "forest" };
        Choice(L.T("Zemin"), Math.Max(0, Array.IndexOf(backgrounds, look.Background)), new[] { "Koyu", "Tema kartı", "Vurgu tonu", "Gece", "Mor", "Orman" }, (l, v) => l.Background = backgrounds[v]);
        Choice(L.T("Cam efekti"), look.Glass, new[] { "Kapalı", "Buzlu", "İnce cam" }, (l, v) => l.Glass = v);
        Choice(L.T("Köşeler"), look.Corners, new[] { "Keskin", "Yumuşak", "Yuvarlak" }, (l, v) => l.Corners = v);
        Choice(L.T("Sabitlenen sütunu"), look.Columns is >= 4 and <= 6 ? look.Columns - 3 : 0, new[] { "Otomatik", "4", "5", "6" }, (l, v) => l.Columns = v == 0 ? 0 : v + 3);
        Choice(L.T("Tüm uygulamalar bölümü"), look.AllView, new[] { "Kategori", "Liste", "Gizle" }, (l, v) => l.AllView = v);
        Choice(L.T("Sık kullanılanlar"), look.Frequent ? 0 : 1, new[] { "Göster", "Gizle" }, (l, v) => l.Frequent = v == 0);
        Choice(L.T("Son dosyalar"), look.Recent ? 0 : 1, new[] { "Göster", "Gizle" }, (l, v) => l.Recent = v == 0);
        void Toggle(string title, bool shown, Action<StartLook, bool> set) =>
            Choice(title, shown ? 0 : 1, new[] { "Göster", "Gizle" }, (l, v) => set(l, v == 0));
        Toggle(L.T("Karşılama"), look.Greeting, (l, v) => l.Greeting = v);
        Toggle(L.T("Hızlı araçlar"), look.Tools, (l, v) => l.Tools = v);
        Toggle(L.T("Saat"), look.Clock, (l, v) => l.Clock = v);
        Toggle(L.T("Takvim"), look.Calendar, (l, v) => l.Calendar = v);
        Toggle(L.T("Çalan müzik"), look.Media, (l, v) => l.Media = v);
        Toggle(L.T("Sistem durumu"), look.System, (l, v) => l.System = v);
        Toggle(L.T("Ajanda"), look.Agenda, (l, v) => l.Agenda = v);
        Toggle(L.T("Boş ajandada özet"), look.AgendaSummary, (l, v) => l.AgendaSummary = v);
        var learn = _manager!.Settings.LearnAppSearch;
        Choice(L.T("Aramada öğrenme"), learn ? 0 : 1, new[] { "Açık", "Kapalı" }, (_, v) => _manager.Settings.LearnAppSearch = v == 0);
        var forget = Small(L.T("Öğrenilen sıralamayı sıfırla"), () => { AppLearning.Clear(); Render(); });
        forget.HorizontalAlignment = HorizontalAlignment.Left;
        forget.Margin = new Thickness(0, 0, 0, 8);
        panel.Children.Add(forget);
        var folders = Line(L.T("Klasör kısayolları"));
        foreach (var folder in FolderShortcuts)
        {
            var chip = Small(L.T(folder.Name), () => SetLook(l =>
            {
                if (!l.Folders.Remove(folder.Key)) l.Folders.Add(folder.Key);
            }));
            chip.Margin = new Thickness(0, 0, 6, 4);
            chip.Tag = look.Folders.Contains(folder.Key) ? "selected" : null;
            folders.Children.Add(chip);
        }
        if (_manager!.Settings.StartHidden is { Count: > 0 } hidden)
        {
            var restore = Small(L.F($"Listelerden kaldırılan {hidden.Count} öğeyi geri getir"), () =>
            {
                _manager.Settings.StartHidden = null;
                _manager.Save();
                Render();
            });
            restore.HorizontalAlignment = HorizontalAlignment.Left;
            restore.Margin = new Thickness(0, 0, 0, 8);
            panel.Children.Add(restore);
        }
        panel.Children.Add(Hint(L.T("Karoları sürükleyerek sırala; sağ tıklayıp adını değiştirebilir ya da kaldırabilirsin. Vurgu rengi ve yazı tipi widget panelindeki \"Görünüm\" sekmesinden gelir.")));
        panel.Margin = new Thickness(0, 0, 14, 0); // Kaydırma çubuğu düğmelerin üstüne binmesin.
        return Scroll(panel);
    }

    private FrameworkElement Results()
    {
        var list = new StackPanel();
        // Windows Başlat'taki sıra: hesap sonucu, uygulamalar, ayarlar, diğerleri.
        static int Rank(Command c) => c.Title.StartsWith("= ", StringComparison.Ordinal) ? 0
            : c.Detail == "Uygulamayı aç" ? 1 : c.Detail == "Windows ayarı" ? 2 : 3;
        foreach (var command in _engine!.Query(_search.Text, _apps, 30).OrderBy(Rank))
        {
            var run = command.Run;
            // Uygulama ve dosya sonuçları kendi ikonuyla görünür ve buradan da sabitlenebilir.
            var target = command.Target;
            var row = Row(command.Title, command.Detail, target is null ? Glyph(command.Icon, 16) : AppIcon(target, 26), () => Run(run));
            if (target is not null) row.ContextMenu = Menu(new DockItem(command.Title, target));
            _results.Add((row, run));
            _targets.Add(target);
            list.Children.Add(row);
        }
        // Uygulama listesi geç gelince kullanıcının okla seçtiği satır değişmez.
        if (_results.Count > 0) Select(Math.Max(0, Enumerable.Range(0, _results.Count).FirstOrDefault(i => KeyOf(i) == _chosen)));
        return Scroll(list);
    }

    private string? _chosen;

    private string KeyOf(int index) => _targets[index] ?? ((TextBlock)((StackPanel)((Grid)_results[index].Row.Content).Children[1]).Children[0]).Text;

    private void Select(int index)
    {
        _selected = (index + _results.Count) % _results.Count;
        for (int i = 0; i < _results.Count; i++)
            _results[i].Row.Background = i == _selected ? ThemeService.Tone("#30FFFFFF") : Brushes.Transparent;
        _results[_selected].Row.BringIntoView();
    }

    private double SideWidth => Look.Size == 0 ? 214 : 262;

    private FrameworkElement Home()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };

        var add = Link(L.T("+ Ekle"), () => { });
        add.ContextMenu = AddMenu();
        add.Click += (_, _) => { add.ContextMenu.PlacementTarget = add; add.ContextMenu.IsOpen = true; };
        panel.Children.Add(Header(L.T("Sabitlenenler"), add, Link(L.T("Tüm uygulamalar  ›"), () => { _allApps = true; Render(); })));

        // Karolar satırı tam doldursun diye sütun sayısı genişlikten hesaplanır.
        double available = Width - 24 - 40 - 48 - (Side() is null ? 0 : SideWidth);
        var pins = Pins();
        var grid = new System.Windows.Controls.Primitives.UniformGrid
            { Columns = Look.Columns > 0 ? Look.Columns : Math.Max(3, (int)(available / (IconSize + 58))) };
        foreach (var pin in pins) grid.Children.Add(Tile(pin));
        _first = grid.Children.Count > 0 ? grid.Children[0] : null;
        panel.Children.Add(grid);
        if (pins.Count == 0)
            panel.Children.Add(Hint(L.T("Henüz sabitlenen yok. \"Tüm uygulamalar\"da bir uygulamaya sağ tıklayıp sabitle.")));

        foreach (var part in AllSection()) panel.Children.Add(part);

        if (Look.Tools)
        {
            var tools = QuickTools();
            tools.Tag = "section";
            panel.Children.Add(tools);
        }

        if (Look.Frequent)
        {
            var frequent = Frequent(pins);
            panel.Children.Add(Header(L.T("Sık kullanılanlar")));
            var two = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            foreach (var (item, seconds) in frequent)
            {
                var row = Row(AppNames.Short(item.Label), $"Son 7 günde {ScreenTime.Format(seconds)}", AppIcon(item.Id, 28), () => Run(() => Launch(item.Id)), wrap: true);
                row.ToolTip = item.Label;
                row.ContextMenu = Suggestion(item);
                two.Children.Add(row);
            }
            panel.Children.Add(two);
            if (frequent.Count == 0)
                panel.Children.Add(Hint(_manager!.Settings.ScreenTimeEnabled
                    ? L.T("Kullandıkça burada belirir.")
                    : L.T("Ekran süresi kaydı kapalı olduğu için boş.")));
        }

        if (Look.Recent && _recent.Count > 0)
        {
            panel.Children.Add(Header(L.T("Son dosyalar")));
            var files = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            foreach (var path in _recent.Where(r => !IsHidden(r)).Take(6))
            {
                var item = new DockItem(Path.GetFileName(path), path) { Renamed = true };
                var row = Row(item.Name, Path.GetFileName(Path.GetDirectoryName(path)) ?? "", AppIcon(path, 26), () => Run(() => Launch(path)));
                row.ToolTip = path;
                row.ContextMenu = Suggestion(item);
                files.Children.Add(row);
            }
            panel.Children.Add(files);
        }
        return LazyScroll(Cards(panel));
    }

    /// <summary>Her bölümü (başlığıyla birlikte) yuvarlatılmış bir cam karta koyar.</summary>
    private static StackPanel Cards(StackPanel flat)
    {
        var cards = new StackPanel { Margin = flat.Margin };
        StackPanel? current = null;
        foreach (var child in flat.Children.OfType<FrameworkElement>().ToList())
        {
            flat.Children.Remove(child);
            // Başlık ve hızlı araçlar yeni bir kart başlatır.
            if (current is null || child.Tag is "section")
            {
                current = new StackPanel();
                cards.Children.Add(new Border
                {
                    Child = current, CornerRadius = new CornerRadius(18), Padding = new Thickness(10, 2, 10, 10), Margin = new Thickness(0, 0, 0, 10),
                    Background = ThemeService.Tone("#12FFFFFF"), BorderBrush = ThemeService.Tone("#1CFFFFFF"), BorderThickness = new Thickness(1),
                });
                // Hızlı araçların başlığı yok; üstten de aynı boşluk kalsın.
                if (child is not DockPanel) child.Margin = new Thickness(0, 8, 0, 0);
            }
            current.Children.Add(child);
        }
        return cards;
    }

    /// <summary>Küçük başlık; sağındaki bağlantılar aynı hizada durur.</summary>
    private static FrameworkElement Header(string title, params Button[] links)
    {
        var header = new DockPanel { Height = 28, Margin = new Thickness(0, 4, 0, 4), Tag = "section" };
        foreach (var link in links.Reverse())
        {
            DockPanel.SetDock(link, Dock.Right);
            header.Children.Add(link);
        }
        header.Children.Add(Heading(title, new Thickness(6, 0, 0, 0)));
        return header;
    }

    private static Button Link(string text, Action click)
    {
        var button = new Button { Content = new TextBlock { Text = text, FontSize = 11.5, Opacity = 0.8 }, Style = FlatStyle, Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) => click();
        return button;
    }

    private ContextMenu AddMenu()
    {
        var menu = new ContextMenu();
        var folder = new MenuItem { Header = L.T("Klasör sabitle…") };
        folder.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Başlat'a sabitlenecek klasör") };
            if (Pick(() => dialog.ShowDialog(this))) Pin(dialog.FolderName);
        };
        var file = new MenuItem { Header = L.T("Dosya ya da program sabitle…") };
        file.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = L.T("Başlat'a sabitlenecek dosya"), DereferenceLinks = false };
            if (Pick(() => dialog.ShowDialog(this))) Pin(dialog.FileName);
        };
        menu.Items.Add(folder);
        menu.Items.Add(file);
        return menu;
    }

    private bool Pick(Func<bool?> show)
    {
        _picking = true;
        Topmost = false; // Seçme penceresi panelin altında kalmasın.
        try
        {
            return show() == true;
        }
        finally
        {
            Topmost = true;
            _picking = false;
            Activate();
        }
    }

    private void Pin(string path)
    {
        var name = Directory.Exists(path) ? Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) : Path.GetFileNameWithoutExtension(path);
        ChangePins(pins =>
        {
            if (!pins.Any(p => p.Id.Equals(path, StringComparison.OrdinalIgnoreCase)))
                pins.Add(new DockItem(name.Length > 0 ? name : path, path));
        });
    }

    /// <summary>Karonun orta yarısına bırakmak "grup yap", kenarları "sırayı değiştir" demektir.</summary>
    public static bool IntoGroup(double x, double width) => x > width * 0.25 && x < width * 0.75;

    /// <summary>İkisi de sabitlenenlerin üst düzeyinde ve sürüklenen grup değilse gruplanabilir.</summary>
    public static bool CanGroup(List<DockItem> pins, string id, string onto) =>
        id != onto && pins.Any(p => p.Id == id && p.Children is null) && pins.Any(p => p.Id == onto);

    public static void DropOn(List<DockItem> pins, string id, string onto, bool into, string newGroupId)
    {
        if (!into || !CanGroup(pins, id, onto))
        {
            Move(pins, id, onto);
            return;
        }
        var source = pins.First(p => p.Id == id);
        var target = pins.First(p => p.Id == onto);
        if (target.Children is not null) AddToGroup(pins, source, target.Id);
        else
        {
            AddToGroup(pins, target, newGroupId, "Grup");
            AddToGroup(pins, source, newGroupId);
        }
    }

    /// <summary>Sürüklenen öğe, bırakıldığı öğenin yerine geçer; aradakiler kayar.</summary>
    public static void Move(List<DockItem> pins, string id, string onto)
    {
        int from = pins.FindIndex(p => p.Id == id), to = pins.FindIndex(p => p.Id == onto);
        if (from < 0 || to < 0 || from == to) return;
        var item = pins[from];
        pins.RemoveAt(from);
        pins.Insert(to, item);
    }

    private static void Power(string question, string arguments)
    {
        if (Dialogs.Confirm(null, L.T("DeskWidgets"), question + L.T(" Kaydedilmemiş işlerin kaybolabilir."), L.T("Evet"), "Vazgeç", dangerous: true))
            Start("shutdown.exe", arguments);
    }

    // ---- Uygulamalar ----

    /// <summary>Sabitlenenler; ilk kullanımda Dock'takilerle başlar.</summary>
    private static List<DockItem> Pins() =>
        _manager!.Settings.StartPins ?? _manager.Settings.DockItems?.ToList() ?? new List<DockItem>();

    private void ChangePins(Action<List<DockItem>> change)
    {
        var pins = Pins().ToList();
        change(pins);
        _manager!.Settings.StartPins = pins;
        _manager.Save();
        Render();
    }

    private static double IconSize => Look.Icons switch { 0 => 28, 2 => 48, _ => 36 };

    private Button Tile(DockItem item)
    {
        double size = IconSize;
        var stack = new StackPanel { Width = size + 46 };
        var icon = item.Children is null ? AppIcon(item.Id, size) : GroupIcon(item, size);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(icon);
        var label = item.Renamed || item.Children is not null ? item.Label : AppNames.Short(item.Label);
        stack.Children.Add(new TextBlock { Text = label, FontSize = 11, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 0) });
        var button = new Button { Content = stack, ToolTip = item.Label, Height = size + 42, Style = FlatStyle, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Click += (_, _) =>
        {
            if (item.Children is null) Run(() => Launch(item.Id));
            else
            {
                _group = item.Id;
                Render();
            }
        };
        button.ContextMenu = Menu(item);
        // Sürükleyip bir karonun ortasına bırakınca grup olur, kenarına bırakınca sıra değişir.
        button.PreviewMouseLeftButtonDown += (_, e) => _pressed = e.GetPosition(this);
        button.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            var moved = e.GetPosition(this) - _pressed;
            if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            button.ReleaseMouseCapture(); // Bırakınca tıklama sayılmasın.
            DragDrop.DoDragDrop(button, new DataObject(PinFormat, item.Id), DragDropEffects.Move);
        };
        button.AllowDrop = true;
        button.RenderTransformOrigin = new Point(0.5, 0.5);
        bool Grouping(DragEventArgs e) => e.Data.GetData(PinFormat) is string id && id != item.Id
            && IntoGroup(e.GetPosition(button).X, button.ActualWidth) && CanGroup(Pins(), id, item.Id);
        button.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(PinFormat) ? DragDropEffects.Move : DragDropEffects.None;
            // Grup olacaksa hedef karo büyür.
            button.RenderTransform = Grouping(e) ? new ScaleTransform(1.15, 1.15) : Transform.Identity;
            e.Handled = true;
        };
        button.DragLeave += (_, _) => button.RenderTransform = Transform.Identity;
        button.Drop += (_, e) =>
        {
            bool into = Grouping(e);
            button.RenderTransform = Transform.Identity;
            if (e.Data.GetData(PinFormat) is string id)
                ChangePins(pins => DropOn(pins, id, item.Id, into, "group:" + Guid.NewGuid().ToString("N")));
        };
        return button;
    }

    /// <summary>Ekran süresine göre son 7 günde en çok kullanılan, sabitlenmemiş en fazla 6 program.</summary>
    private List<(DockItem Item, int Seconds)> Frequent(List<DockItem> pins)
    {
        var usage = ScreenTime.Shared.Top(DateTime.Today, 7)
            .Where(u => !Ignored.Contains(Path.GetFileNameWithoutExtension(u.Key)) && File.Exists(u.Key))
            .Take(30)
            .Select(u => (Exe: u.Key, Name: AppNames.Clean(Describe(u.Key)), Seconds: u.Value))
            .ToList();
        var known = usage.Select(u => u.Name).Concat(_apps.Select(a => a.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Aynı uygulamanın parçaları (arayüz, başlatıcı) tek satırda toplanır.
        var found = new List<(DockItem, int)>();
        foreach (var group in usage.GroupBy(u => AppNames.Merge(u.Name, known), StringComparer.OrdinalIgnoreCase)
                     .Where(g => g.Sum(u => u.Seconds) >= 60).OrderByDescending(g => g.Sum(u => u.Seconds)))
        {
            if (found.Count == 6) break;
            string name = group.Key, exe = group.First().Exe;
            if (Flatten(pins).Any(p => p.Label.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            // Uygulama listesindeki karşılığı varsa o açılır: doğru ikon ve doğru başlatma yolu onda.
            // Dosya açıklaması farklı bir ad taşıyabilir (ör. ChatGPT.exe); o zaman dosya adıyla aranır.
            var file = Path.GetFileNameWithoutExtension(exe).Split('.')[0];
            var app = _apps.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? _apps.FirstOrDefault(a => a.Name.Equals(file, StringComparison.OrdinalIgnoreCase));
            if (app is not null) name = app.Name;
            // Mağaza uygulamaları exe yolundan açılamaz.
            if (app is null && exe.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)) continue;
            var id = app?.Id ?? exe;
            if (IsHidden(id) || Flatten(pins).Any(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase) || p.Label.Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            if (found.Any(f => f.Item1.Id.Equals(id, StringComparison.OrdinalIgnoreCase))) continue;
            found.Add((new DockItem(name, id), group.Sum(u => u.Seconds)));
        }
        return found;
    }

    private static string Describe(string exe)
    {
        try
        {
            var description = FileVersionInfo.GetVersionInfo(exe).FileDescription;
            if (!string.IsNullOrWhiteSpace(description) && description.Length <= 40 && !description.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                return description.Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return Path.GetFileNameWithoutExtension(exe);
    }

    private static void Launch(string id)
    {
        if (File.Exists(id) || Directory.Exists(id)) Start(id);
        else if (Start("explorer.exe", $"shell:AppsFolder\\{id}") && _manager!.Settings.LearnAppSearch) AppLearning.Record(id);
    }

    private static bool Start(string file, string arguments = "", bool elevated = false)
    {
        try
        {
            var info = new ProcessStartInfo(file, arguments) { UseShellExecute = true };
            if (elevated) info.Verb = "runas"; // Windows kendi onay penceresini gösterir.
            if (File.Exists(file)) info.WorkingDirectory = Path.GetDirectoryName(file) ?? "";
            Process.Start(info);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("Başlat panelinden açılamadı", ex);
            return false;
        }
    }

    // ---- Küçük parçalar ----

    private static Image AppIcon(string id, double size)
    {
        return Picture(ShellIcon.Get(IconName(id)), size);
    }

    private static string IconName(string id) => File.Exists(id) || Directory.Exists(id) ? id : $"shell:AppsFolder\\{id}";

    private static Image Picture(BitmapSource? source, double size)
    {
        var image = new Image { Source = ShellIcon.Fit(source, size), Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    private static TextBlock Glyph(string glyph, double size) => new()
    {
        Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = size,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    private static Button Row(string title, string detail, FrameworkElement icon, Action click, bool wrap = false)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap });
        if (detail.Length > 0) text.Children.Add(new TextBlock { Text = detail, FontSize = 11, Opacity = 0.55, TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(text, 1);
        grid.Children.Add(icon);
        grid.Children.Add(text);
        var button = new Button { Content = grid, Style = FlatStyle, Padding = new Thickness(4, 5, 4, 5), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        button.Click += (_, _) => click();
        return button;
    }

    private static Button Small(string text, Action click)
    {
        // Yükseklik sabitlenmez: kuyruklu harfler (p, y, ğ, ç) kesilmesin diye yazıya göre büyür.
        var button = new Button { Content = new TextBlock { Text = text, FontSize = 11.5 }, Style = (Style)Application.Current.FindResource("PanelButton"),
            MinHeight = 30, Padding = new Thickness(13, 4, 13, 5), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) => click();
        return button;
    }

    private static TextBlock Heading(string text, Thickness margin = default) =>
        new() { Text = L.T(text), FontSize = 12, FontWeight = FontWeights.SemiBold, Opacity = 0.75, Margin = margin, VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Hint(string text) =>
        new() { Text = L.T(text), FontSize = 12, Opacity = 0.55, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };

    private static ScrollViewer Scroll(FrameworkElement child) =>
        new() { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool LockWorkStation();
}

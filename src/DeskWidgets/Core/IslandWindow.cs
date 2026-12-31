using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.NowPlaying;

namespace DeskWidgets.Core;

/// <summary>
/// Birleşik üst panel (Ctrl+Alt+P): ekranın üstünde açılır, simgelerle sekmeler arasında geçilir.
/// Müzik, takvim, pano, raf, ekran görüntüleri ve denetim merkezi tek yerde. Dışarı tıklanınca kapanır;
/// iğne düğmesiyle açık tutulabilir (rafa dosya sürüklerken gerekli).
/// </summary>
public sealed class IslandWindow : Window
{
    /// <summary>Sekmeyi oluşturur; ikinci değer sekmeden çıkarken çağrılır (zamanlayıcıları durdurmak için).</summary>
    private sealed record Tab(string Id, string Glyph, string Title, Func<(FrameworkElement View, Action? Leave)> Build);

    private static IslandWindow? _open;
    private static WidgetManager? _manager;
    private static AssistantService? _assistant;
    private static ClipboardHistoryService? _clipboard;

    private readonly IntPtr _target;
    private readonly string _monitor;
    private readonly List<Tab> _tabs;
    private readonly StackPanel _strip = new() { Orientation = Orientation.Horizontal };
    private readonly Border _content = new() { Margin = new Thickness(0, 10, 0, 0), MinWidth = 440 };
    private readonly Border _root;
    private readonly TranslateTransform _slide = new(0, -14);
    private Action? _leave;
    private Button? _pin;
    private bool _pinned, _suspended, _closing;
    private string _current = "";
    private readonly bool _onboarding;
    internal Grid OnboardingHost { get; } = new();
    internal event Action<string>? OnboardingTabSelected;

    internal static IslandWindow? CreateOnboarding(string tab) => _manager is null ? null :
        new IslandWindow(_manager, _assistant!, _clipboard!, IntPtr.Zero, tab, onboarding: true);

    internal FrameworkElement? FindOnboardingTab(string id) =>
        _strip.Children.OfType<Button>().FirstOrDefault(button => Equals(button.Tag, id));

    internal void SelectOnboardingTab(string id) => Select(id);

    public static void Configure(WidgetManager manager, AssistantService assistant, ClipboardHistoryService clipboard)
    {
        _manager = manager;
        _assistant = assistant;
        _clipboard = clipboard;
    }

    /// <summary>Açıksa kapatır; kapalıysa açar. <paramref name="tab"/> verilirse o sekmeyle açılır (açıksa ona geçer).</summary>
    public static void Toggle(string? tab = null)
    {
        if (_manager is null) return;
        if (_open is not null)
        {
            if (tab is null || _open._current == tab) _open.Dismiss();
            else _open.Select(tab);
            return;
        }
        _open = new IslandWindow(_manager, _assistant!, _clipboard!, GetForegroundWindow(), tab ?? _manager.Settings.IslandTab);
        _open.Show();
        _open.Activate();
    }

    private IslandWindow(WidgetManager manager, AssistantService assistant, ClipboardHistoryService clipboard, IntPtr target, string tab,
        bool onboarding = false)
    {
        _target = target;
        _monitor = target == IntPtr.Zero
            ? System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).DeviceName
            : System.Windows.Forms.Screen.FromHandle(target).DeviceName;
        _onboarding = onboarding;
        _tabs = new List<Tab>
        {
            new("music", "", L.T("Müzik"), () => MusicTab(manager)),
            new("calendar", "", L.T("Takvim"), () => (CalendarPanel.Build(manager, assistant), null)),
            new("clipboard", "", L.T("Pano"), () => onboarding
                ? (OnboardingDemos.Clipboard(Dismiss), null) : ClipboardTab(clipboard)),
            new("shelf", "", L.T("Raf"), () => onboarding ? (OnboardingDemos.Shelf(), null) :
                (new ShelfView(manager.Settings, manager.Save, showClose: false), null)),
            new("screens", "", L.T("Ekran görüntüleri"), () => ScreensTab(manager)),
            new("processes", "\uE71D", L.T("Programlar"), () => (new ProcessView(manager), null)),
            new("control", "", L.T("Denetim merkezi"), () => (ControlCenter.Build(manager, assistant, Dismiss, () => WindowPinner.Toggle(_target)), null)),
        };

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;

        var bar = new Grid();
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _strip.HorizontalAlignment = HorizontalAlignment.Left;
        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        _pin = Flat("", L.T("Açık tut"), 30, TogglePin);
        tools.Children.Add(_pin);
        tools.Children.Add(Flat("", L.T("Kapat  (Esc)"), 30, Dismiss));
        Grid.SetColumn(tools, 1);
        bar.Children.Add(_strip);
        bar.Children.Add(tools);

        var line = new Border { Height = 1, Margin = new Thickness(0, 8, 0, 0), Background = (Brush)FindResource("CardBorder") };
        var column = new StackPanel();
        column.Children.Add(bar);
        column.Children.Add(line);
        column.Children.Add(_content);

        _root = new Border
        {
            Style = (Style)FindResource("WidgetCard"), Child = column, Opacity = 0,
            RenderTransform = _slide,
        };
        OnboardingHost.Children.Add(_root);
        Content = OnboardingHost;

        foreach (var item in _tabs) _strip.Children.Add(TabButton(item));
        Select(_tabs.Any(t => t.Id == tab) ? tab : _tabs[0].Id);

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (!onboarding || !OnboardingService.TryClose()) Dismiss();
            }
        };
        if (!onboarding)
            Deactivated += (_, _) => Dispatcher.BeginInvoke(new Action(CloseIfLeft), System.Windows.Threading.DispatcherPriority.Background);
        SizeChanged += (_, _) => Center();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Center);
        Loaded += (_, _) =>
        {
            Center();
            if (onboarding && !OnboardingAnimations.Enabled)
            {
                _root.Opacity = 1;
                _slide.Y = 0;
            }
            else
            {
                _root.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(onboarding ? 230 : 140)));
                _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(onboarding ? 250 : 190)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
        };
        Closed += (_, _) =>
        {
            _leave?.Invoke();
            if (_open == this) _open = null;
        };
    }

    private void Center()
    {
        if (PresentationSource.FromVisual(this) is null || ActualWidth <= 0 || ActualHeight <= 0) return;
        var area = DisplayLayout.Resolve(_monitor).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        DisplayLayout.Place(this, DisplayLayout.PopupPosition(area,
            new System.Drawing.Size((int)Math.Ceiling(ActualWidth * dpi.DpiScaleX),
                (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY)),
            new System.Drawing.Point(area.Left + area.Width / 2, area.Top + (int)(8 * dpi.DpiScaleY)), above: false));
    }

    private void Select(string id)
    {
        var tab = _tabs.First(t => t.Id == id);
        _leave?.Invoke();
        _current = id;
        if (!_onboarding) _manager!.Settings.IslandTab = id;
        var (view, leave) = tab.Build();
        _leave = leave;
        _content.Child = view;
        if (_onboarding)
        {
            _content.IsEnabled = id is "clipboard" or "shelf";
            OnboardingAnimations.Enter(view);
        }

        foreach (Button button in _strip.Children)
            Paint(button, (string)button.Tag == id);
        // Sekme değişince pencere boyu da değişir; ortada kalsın.
        UpdateLayout();
        Center();
        if (_onboarding) OnboardingTabSelected?.Invoke(id);
    }

    private Button TabButton(Tab tab)
    {
        var button = Flat(tab.Glyph, tab.Title, 38, () => Select(tab.Id));
        button.Tag = tab.Id;
        button.FontSize = 16;
        button.Margin = new Thickness(0, 0, 2, 0);
        return button;
    }

    private static void Paint(Button button, bool selected)
    {
        if (selected)
        {
            button.SetResourceReference(Control.ForegroundProperty, "Accent");
            button.Background = ThemeService.Tone("#26FFFFFF");
        }
        else
        {
            button.Foreground = ThemeService.Ink;
            button.Background = Brushes.Transparent;
        }
    }

    private static Button Flat(string glyph, string tip, double size, Action click)
    {
        var button = new Button
        {
            Content = glyph, ToolTip = tip, Width = size, Height = size, FontSize = 13,
            Style = (Style)Application.Current.FindResource("IconButton"),
        };
        button.Click += (_, _) => click();
        return button;
    }

    private void TogglePin()
    {
        _pinned = !_pinned;
        if (_pinned) _pin!.SetResourceReference(Control.ForegroundProperty, "Accent");
        else _pin!.Foreground = ThemeService.Ink;
        _pin.ToolTip = _pinned ? L.T("Açık tutma: kapat") : L.T("Açık tut");
    }

    private (FrameworkElement, Action?) MusicTab(WidgetManager manager)
    {
        // Masaüstündeki müzik widget'ı varsa ayarları (sözler açık mı vb.) onunla ortak kullanılır.
        var widget = new NowPlayingWidget();
        var config = manager.Settings.Widgets.FirstOrDefault(w => w.Type == "nowplaying");
        if (config is not null) widget.Config = config;
        widget.SettingsChanged += (_, _) => manager.Save();
        widget.OnStart();
        return (widget, widget.OnStop);
    }

    private (FrameworkElement, Action?) ClipboardTab(ClipboardHistoryService history)
    {
        var view = new ClipboardView(history, item =>
        {
            if (!ClipPaster.SetClipboard(item)) return;
            Dismiss();
            _ = ClipPaster.PasteIntoAsync(_target);
        }, Dismiss);
        Dispatcher.BeginInvoke(new Action(view.FocusSearch), System.Windows.Threading.DispatcherPriority.Input);
        return (view, null);
    }

    private (FrameworkElement, Action?) ScreensTab(WidgetManager manager)
    {
        var view = new ScreenView(manager, showClose: false);
        // Yakalama sırasında panel ekrandan çekilir; bu sırada dışarı tıklama sayılmaz.
        view.Capturing += capturing =>
        {
            _suspended = capturing;
            if (capturing) Hide();
            else
            {
                Show();
                Activate();
            }
        };
        return (view, null);
    }

    private void CloseIfLeft()
    {
        if (_closing || _pinned || _suspended || PopupGuard.Held || IsActive) return;
        // Açılır menüler (ör. denetim merkezindeki) başka pencere sayılabilir; ayrı pencereye geçildiyse kapat.
        if (OwnedWindows.Count > 0) return;
        Dismiss();
    }

    private void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
}

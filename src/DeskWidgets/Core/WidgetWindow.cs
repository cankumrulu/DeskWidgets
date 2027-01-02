using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DeskWidgets.Core;

/// <summary>
/// Her widget'ı taşıyan kenarlıksız, şeffaf pencere.
/// Sürükleme, konum kaydı, sağ tık menüsü ve Alt+Tab'dan gizleme burada.
/// </summary>
public sealed class WidgetWindow : Window
{
    private readonly WidgetManager _manager;

    public WidgetBase Widget { get; }
    public WidgetConfig Config => Widget.Config;

    public WidgetWindow(WidgetBase widget, WidgetManager manager, string title)
    {
        Widget = widget;
        _manager = manager;

        Title = title;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;

        Left = Config.Left;
        Top = Config.Top;
        Topmost = Config.Topmost;
        Opacity = Math.Clamp(Config.Opacity, 0.2, 1.0);

        Content = widget;
        ApplyScale(manager.Settings.Scale);
        ContextMenu = BuildContextMenu();

        SourceInitialized += (_, _) => HideFromAltTab();
        SizeChanged += (_, _) => FitToWorkArea();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(FitToWorkArea);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
        Loaded += (_, _) =>
        {
            EnsureOnScreen();
            Widget.OnStart();
        };
        Closed += (_, _) =>
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
            Widget.OnStop();
        };
    }

    private void DisplaySettingsChanged(object? sender, EventArgs args) =>
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!IsVisible) return;
            EnsureOnScreen();
            FitToWorkArea();
        }));

    /// <summary>Genel ölçek ile bu widget'ın boyutunun çarpımı.</summary>
    internal double Scale { get; private set; } = 1;

    public void ApplyScale(double scale)
    {
        Scale = Math.Clamp(scale, 0.6, 1.6) * Math.Clamp(Config.Size, 0.7, 1.4);
        Widget.LayoutTransform = new ScaleTransform(Scale, Scale);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.Handled || _manager.Settings.Locked) return;

        double startLeft = Left, startTop = Top;
        try
        {
            DragMove(); // Fare bırakılana kadar bloklar.
        }
        catch (InvalidOperationException)
        {
            return;
        }

        // Sadece tıklamada kaydetme: ekrana sığdırmak için geçici kaydırılmış olabilir.
        if (Left == startLeft && Top == startTop) return;

        _manager.Snap(this);
        Config.Left = Left;
        Config.Top = Top;
        _manager.Save();
    }

    /// <summary>
    /// Widget büyüyüp (ör. sözler açılınca) alttan taşarsa yukarı kaydırır, küçülünce kayıtlı yerine döner.
    /// Kayıtlı konum değişmez. Yalnızca ana ekrandaki widget'lara uygulanır.
    /// </summary>
    private void FitToWorkArea()
    {
        if (PresentationSource.FromVisual(this) is null || ActualWidth <= 0 || ActualHeight <= 0) return;
        var area = DisplayLayout.WorkArea(this);
        if (Config.Left + ActualWidth / 2 < area.Left || Config.Left + ActualWidth / 2 > area.Right ||
            Config.Top < area.Top - ShadowMargin || Config.Top > area.Bottom) return;

        // Gölge payı ekran dışında kalabilir.
        double highestAllowed = area.Bottom + ShadowMargin - ActualHeight;
        Top = Math.Max(area.Top - ShadowMargin, Math.Min(Config.Top, highestAllowed));
        // Büyütülen ya da genişleyen kart sağ kenardan taşmaz; kayıtlı konum değişmez.
        Left = Math.Max(area.Left - ShadowMargin, Math.Min(Config.Left, area.Right + ShadowMargin - ActualWidth));
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = Title, IsEnabled = false });
        menu.Items.Add(new Separator());

        var custom = Widget.GetMenuItems().ToList();
        foreach (var item in custom) menu.Items.Add(item);
        if (custom.Count > 0) menu.Items.Add(new Separator());

        var topmost = new MenuItem { Header = L.T("Her zaman üstte"), IsCheckable = true, IsChecked = Config.Topmost };
        topmost.Click += (_, _) =>
        {
            Topmost = Config.Topmost = topmost.IsChecked;
            _manager.Save();
        };
        menu.Items.Add(topmost);

        var sizeMenu = new MenuItem { Header = L.T("Boyut") };
        foreach (var (name, size) in new[] { ("Küçük", 0.85), ("Orta", 1.0), ("Büyük", 1.2) })
        {
            var item = new MenuItem { Header = L.T(name), IsCheckable = true, IsChecked = Math.Abs(Config.Size - size) < .01 };
            item.Click += (_, _) =>
            {
                Config.Size = size;
                ApplyScale(_manager.Settings.Scale);
                foreach (MenuItem other in sizeMenu.Items) other.IsChecked = ReferenceEquals(other, item);
                _manager.Save();
            };
            sizeMenu.Items.Add(item);
        }
        menu.Items.Add(sizeMenu);

        var opacityMenu = new MenuItem { Header = L.T("Saydamlık") };
        foreach (var percent in new[] { 100, 85, 70, 55, 40 })
        {
            var item = new MenuItem
            {
                Header = $"%{percent}",
                IsCheckable = true,
                IsChecked = Math.Abs(Config.Opacity * 100 - percent) < 1,
            };
            item.Click += (_, _) =>
            {
                Config.Opacity = percent / 100.0;
                Opacity = Config.Opacity;
                foreach (MenuItem other in opacityMenu.Items) other.IsChecked = ReferenceEquals(other, item);
                _manager.Save();
            };
            opacityMenu.Items.Add(item);
        }
        menu.Items.Add(opacityMenu);

        menu.Items.Add(new Separator());
        var panel = new MenuItem { Header = L.T("Widget paneli…") };
        panel.Click += (_, _) => PanelWindow.Open(_manager);
        menu.Items.Add(panel);

        var remove = new MenuItem { Header = L.T("Widget'ı kaldır") };
        remove.Click += (_, _) => _manager.Remove(this);
        menu.Items.Add(remove);

        return menu;
    }

    /// <summary>Kayıtlı konum artık ekran dışındaysa (monitör çıkarıldı vb.) widget'ı geri getirir.</summary>
    private void EnsureOnScreen()
    {
        var bounds = DisplayLayout.Bounds(this);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        bool visible = System.Windows.Forms.Screen.AllScreens.Any(screen =>
        {
            var intersection = System.Drawing.Rectangle.Intersect(bounds, screen.WorkingArea);
            return intersection.Width >= Math.Min(bounds.Width, 40 * dpi.DpiScaleX) &&
                   intersection.Height >= Math.Min(bounds.Height, 40 * dpi.DpiScaleY);
        });
        if (visible) return;

        var area = DisplayLayout.ForWindow(this).WorkingArea;
        var position = DisplayLayout.PopupPosition(area, bounds.Size,
            new System.Drawing.Point(area.Right - bounds.Width / 2 - (int)(20 * dpi.DpiScaleX),
                area.Top + (int)(20 * dpi.DpiScaleY)), above: false);
        DisplayLayout.Place(this, position);
        Config.Left = Left;
        Config.Top = Top;
        _manager.Save();
    }

    internal const double ShadowMargin = 12; // WidgetCard stilindeki Margin.
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private void HideFromAltTab()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);
    }
}

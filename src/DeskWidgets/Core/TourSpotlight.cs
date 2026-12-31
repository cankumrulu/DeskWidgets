using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeskWidgets.Docking;

namespace DeskWidgets.Core;

/// <summary>
/// Tur sırasında ekranı hafifçe karartıp anlatılan öğeyi aydınlatan katman: halka bir öğeden diğerine kayar,
/// nabız gibi atar ve yanında adını söyleyen bir balon durur. Tıklamaları geçirir, odak almaz.
/// </summary>
internal sealed class TourSpotlight : Window
{
    private sealed class Layer : FrameworkElement
    {
        public static readonly DependencyProperty HoleProperty = DependencyProperty.Register(
            nameof(Hole), typeof(Rect), typeof(Layer), new FrameworkPropertyMetadata(new Rect(0, 0, 1, 1), FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty PulseProperty = DependencyProperty.Register(
            nameof(Pulse), typeof(double), typeof(Layer), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public Rect Hole { get => (Rect)GetValue(HoleProperty); set => SetValue(HoleProperty, value); }
        public double Pulse { get => (double)GetValue(PulseProperty); set => SetValue(PulseProperty, value); }

        protected override void OnRender(DrawingContext context)
        {
            var hole = Hole;
            var dim = new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(new Rect(RenderSize)), new RectangleGeometry(hole, 10, 10));
            context.DrawGeometry(new SolidColorBrush(Color.FromArgb(0x8C, 0, 0, 0)), null, dim);

            var accent = ((SolidColorBrush)Application.Current.FindResource("Accent")).Color;
            context.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(accent), 2.5), hole, 10, 10);
            // Dışarı doğru yayılıp sönen ikinci halka.
            var wave = hole;
            wave.Inflate(Pulse * 14, Pulse * 14);
            var fading = Color.FromArgb((byte)(200 * (1 - Pulse)), accent.R, accent.G, accent.B);
            context.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(fading), 3), wave, 10 + Pulse * 8, 10 + Pulse * 8);
        }
    }

    private readonly Layer _layer = new();
    private readonly Canvas _canvas = new();
    private readonly TextBlock _text = new() { FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 260, Foreground = Brushes.White };
    private readonly Border _bubble;
    private bool _placed;

    public TourSpotlight(bool onboarding = false)
    {
        Title = L.T("DeskWidgets tur vurgusu");
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;

        _bubble = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 9, 14, 9), Child = _text, BorderThickness = new Thickness(1.5), Background = ThemeService.Brush("#F217171C") };
        _bubble.SetResourceReference(Border.BorderBrushProperty, "Accent");
        _bubble.SetResourceReference(TextElementFontFamily, "UiFont");
        _canvas.Children.Add(_bubble);
        var grid = new Grid();
        grid.Children.Add(_layer);
        grid.Children.Add(_canvas);
        Content = grid;

        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            // Tıklamayı geçir, Alt+Tab'da görünme, odak alma.
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x20 | 0x80 | 0x08000000);
        };
        if (!onboarding)
            _layer.BeginAnimation(Layer.PulseProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(1.3)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private static DependencyProperty TextElementFontFamily => System.Windows.Documents.TextElement.FontFamilyProperty;

    /// <summary>Balonun ekrandaki yeri (piksel); tur kartı onu örtmemek için kullanır.</summary>
    internal Rect? LabelBounds { get; private set; }

    internal void PointOnMonitor(Rect screenTarget, System.Drawing.Rectangle bounds, string label, bool newTarget)
    {
        OnboardingTargetResolver.Place(this, bounds, resize: true);
        UpdateLayout();
        var target = new Rect(_layer.PointFromScreen(screenTarget.TopLeft), _layer.PointFromScreen(screenTarget.BottomRight));
        target.Inflate(5, 4);
        target.Intersect(new Rect(_layer.RenderSize));
        if (target.IsEmpty) return;

        var previous = _layer.Hole;
        _layer.BeginAnimation(Layer.HoleProperty, null);
        _layer.Hole = target;
        if (_placed && newTarget && OnboardingAnimations.Enabled)
            _layer.BeginAnimation(Layer.HoleProperty, new RectAnimation(previous, target, OnboardingAnimations.Duration(340))
                { EasingFunction = OnboardingAnimations.Ease(), FillBehavior = FillBehavior.Stop });
        if (newTarget && OnboardingAnimations.Enabled)
            _layer.BeginAnimation(Layer.PulseProperty, new DoubleAnimation(0, 1, OnboardingAnimations.Duration(430))
                { EasingFunction = OnboardingAnimations.Ease() });

        _text.Text = label;
        _bubble.Background = ThemeService.Tone("#F217171C");
        _text.Foreground = ThemeService.Ink;
        _bubble.Measure(new Size(300, 160));
        var size = _bubble.DesiredSize;
        bool below = target.Bottom + size.Height + 20 < _layer.ActualHeight;
        _text.Text = (below ? "↑  " : "↓  ") + label;
        _bubble.Measure(new Size(300, 160));
        size = _bubble.DesiredSize;
        double left = Math.Clamp(target.X + (target.Width - size.Width) / 2, 8, Math.Max(8, _layer.ActualWidth - size.Width - 8));
        double top = Math.Clamp(below ? target.Bottom + 12 : target.Top - size.Height - 12,
            8, Math.Max(8, _layer.ActualHeight - size.Height - 8));
        Canvas.SetLeft(_bubble, left);
        Canvas.SetTop(_bubble, top);
        LabelBounds = new Rect(_layer.PointToScreen(new Point(left, top)), _layer.PointToScreen(new Point(left + size.Width, top + size.Height)));
        if (newTarget) OnboardingAnimations.Enter(_bubble, below ? -6 : 6);
        _placed = true;
    }

    /// <summary>Halkayı <paramref name="target"/> dikdörtgenine (ekran koordinatı, DIP) kaydırır.</summary>
    public void Point(Rect target, string label)
    {
        target.Inflate(5, 4);
        target.Intersect(new Rect(1, 1, Width - 2, Height - 2));
        if (target.IsEmpty) return;

        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        var duration = TimeSpan.FromMilliseconds(_placed ? 480 : 1);
        if (!_placed) _layer.Hole = new Rect(Width / 2 - 100, Height / 2 - 60, 200, 120);
        _layer.BeginAnimation(Layer.HoleProperty, new RectAnimation(target, _placed ? duration : TimeSpan.FromMilliseconds(520)) { EasingFunction = ease });

        _text.Text = label;
        _bubble.Measure(new Size(300, 200));
        var size = _bubble.DesiredSize;
        double x = Math.Clamp(target.X + target.Width / 2 - size.Width / 2, 10, Math.Max(10, Width - size.Width - 10));
        double y = target.Bottom + 18 + size.Height < Height ? target.Bottom + 18 : target.Y - size.Height - 18;
        if (!_placed)
        {
            // Konumu henüz olmayan (NaN) bir değerden canlandırılamaz; ilk yerleşimde doğrudan koy.
            Canvas.SetLeft(_bubble, x);
            Canvas.SetTop(_bubble, y);
        }
        _bubble.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(x, duration) { EasingFunction = ease });
        _bubble.BeginAnimation(Canvas.TopProperty, new DoubleAnimation(y, duration) { EasingFunction = ease });
        _bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)));
        _placed = true;
    }

    public void FadeTo(double opacity) => BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(220)));

    // ---- Hedefleri ekranda bulma ----

    /// <summary>
    /// "bar:ad" üst çubuk öğesi, "bar" üst çubuğun tamamı, "dock", "tray", "widget". Ekranda yoksa (kapalı, gizli) null.
    /// </summary>
    public static Rect? Locate(string target)
    {
        var windows = Application.Current.Windows.OfType<Window>().ToList();
        if (target.StartsWith("bar", StringComparison.Ordinal))
        {
            var bar = windows.OfType<TopBarWindow>().FirstOrDefault(w => w.IsVisible);
            if (bar is null) return null;
            return target == "bar" ? new Rect(bar.Left, bar.Top, bar.ActualWidth, bar.ActualHeight) : bar.Locate(target[4..]);
        }
        var screen = new Size(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        switch (target)
        {
            case "dock":
                var dock = windows.OfType<DockWindow>().FirstOrDefault(w => w.IsVisible);
                return dock is null ? null : new Rect(dock.Left, screen.Height - dock.ShelfHeight, dock.ActualWidth, dock.ShelfHeight);
            case "tray":
                return Tray() ?? new Rect(screen.Width - 230, screen.Height - 44, 228, 42);
            case "widget":
                var widget = windows.OfType<WidgetWindow>().FirstOrDefault(w => w.IsVisible && w.ActualWidth > 0);
                return widget is null ? null : new Rect(widget.Left, widget.Top, widget.ActualWidth, widget.ActualHeight);
            default:
                return null;
        }
    }

    /// <summary>Görev çubuğundaki bildirim alanı; görev çubuğu gizliyse null.</summary>
    private static Rect? Tray()
    {
        var taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero || !IsWindowVisible(taskbar)) return null;
        var area = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (area == IntPtr.Zero || !GetWindowRect(area, out var r) || r.Right - r.Left < 20) return null;
        double scale = GetDpiForWindow(taskbar) / 96.0;
        if (scale <= 0) return null;
        return new Rect(r.Left / scale, r.Top / scale, (r.Right - r.Left) / scale, (r.Bottom - r.Top) / scale);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
}

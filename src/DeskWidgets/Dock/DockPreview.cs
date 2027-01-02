using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DeskWidgets.Core;
using DeskWidgets.Tools;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Docking;

/// <summary>
/// Dock ikonunun üstünde açık pencerelerin canlı küçük görüntüleri. Tıkla: öne getir, ×: kapat.
/// DWM küçük görüntüleri saydam (katmanlı) pencerelere çizilemediği için bu pencere opak.
/// </summary>
public sealed class DockPreview : Window
{
    private const double CardWidth = 210, ThumbHeight = 124;
    private const int MaxCards = 6;

    private readonly StackPanel _cards = new() { Orientation = Orientation.Horizontal };
    private readonly List<(IntPtr Source, FrameworkElement Area, IntPtr Thumbnail)> _thumbnails = new();
    private readonly System.Drawing.Point _anchor;

    public DockPreview(IEnumerable<IntPtr> windows, System.Drawing.Point anchor)
    {
        _anchor = anchor;

        Title = L.T("DeskWidgets Önizleme");
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = ThemeService.Tone("#FF1E1E25");
        Foreground = ThemeService.Ink;
        var surface = new Border { Child = _cards, Padding = new Thickness(6) };
        surface.SetResourceReference(Border.BackgroundProperty, "GlassPopup");
        Content = surface;

        foreach (var window in windows.Take(MaxCards)) _cards.Children.Add(Card(window));

        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x80 | 0x08000000);
            int round = 2;
            DwmSetWindowAttribute(handle, 33, ref round, sizeof(int));
        };
        SizeChanged += (_, _) => Arrange();
        ContentRendered += (_, _) => Arrange();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(new Action(Arrange));
        Closed += (_, _) =>
        {
            foreach (var item in _thumbnails) DwmUnregisterThumbnail(item.Thumbnail);
            _thumbnails.Clear();
        };
    }

    /// <summary>Fare önizlemenin üstünde (ya da Dock ile arasındaki boşlukta) mı?</summary>
    public bool ContainsCursor()
    {
        var cursor = Forms.Cursor.Position;
        var bounds = DisplayLayout.Bounds(this);
        bounds.Height += (int)(14 * VisualTreeHelper.GetDpi(this).DpiScaleY);
        return bounds.Contains(cursor);
    }

    private FrameworkElement Card(IntPtr window)
    {
        var title = new StringBuilder(200);
        GetWindowText(window, title, title.Capacity);

        var close = new TextBlock
        {
            Text = "", FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = 10,
            Width = 22, Height = 20, Padding = new Thickness(0, 5, 0, 0), TextAlignment = TextAlignment.Center,
            Background = Brushes.Transparent, ToolTip = L.T("Pencereyi kapat"),
        };
        var header = new DockPanel();
        DockPanel.SetDock(close, System.Windows.Controls.Dock.Right);
        header.Children.Add(close);
        header.Children.Add(new TextBlock
        {
            Text = title.ToString(), FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });

        var area = new Border { Height = ThumbHeight, Margin = new Thickness(0, 4, 0, 0), Tag = window };
        var stack = new StackPanel();
        stack.Children.Add(header);
        stack.Children.Add(area);
        var card = new Border
        {
            Child = stack, Width = CardWidth, Padding = new Thickness(8, 6, 8, 8), CornerRadius = new CornerRadius(8),
            Background = Brushes.Transparent, Cursor = Cursors.Hand,
        };
        card.MouseEnter += (_, _) => card.Background = ThemeService.Tone("#1FFFFFFF");
        card.MouseLeave += (_, _) => card.Background = Brushes.Transparent;
        card.MouseLeftButtonUp += (_, _) =>
        {
            Close();
            Bring(window);
        };
        close.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            WindowArranger.Close(window);
            foreach (var item in _thumbnails.Where(t => t.Source == window).ToList())
            {
                DwmUnregisterThumbnail(item.Thumbnail);
                _thumbnails.Remove(item);
            }
            _cards.Children.Remove(card);
            if (_cards.Children.Count == 0) Close();
        };
        return card;
    }

    /// <summary>
    /// Pencereyi Alt+Tab gibi öne getirir. Windows öne getirme isteğini bazen sessizce reddeder; o durumda
    /// öndeki pencerenin girdi kuyruğuna bağlanılır, o da yetmezse görev değiştirici çağrısı kullanılır.
    /// </summary>
    public static void Bring(IntPtr window)
    {
        if (IsIconic(window)) ShowWindowAsync(window, 9);
        // Açık bir iletişim kutusu varsa odağı pencerenin kendisi değil o alır.
        var target = GetLastActivePopup(window);
        if (target == IntPtr.Zero || !IsWindowVisible(target)) target = window;
        SetForegroundWindow(target);
        if (GetForegroundWindow() == target) return;

        var front = GetForegroundWindow();
        uint ours = GetCurrentThreadId(), theirs = front == IntPtr.Zero ? 0 : GetWindowThreadProcessId(front, IntPtr.Zero);
        // Yanıt vermeyen bir pencereye bağlanmak Dock'u da kilitler.
        if (theirs != 0 && theirs != ours && !IsHungAppWindow(front) && AttachThreadInput(ours, theirs, true))
        {
            BringWindowToTop(target);
            SetForegroundWindow(target);
            AttachThreadInput(ours, theirs, false);
        }
        if (GetForegroundWindow() != target) SwitchToThisWindow(target, true);
        Confirm(window, target);
    }

    /// <summary>
    /// Küçültülmüş pencere bazen geri açma isteğini yutar; o zaman görev çubuğunun gönderdiği komut yollanır.
    /// Yine de öne gelmezse nedenini sonradan bulabilmek için kayıt düşer: yalnızca program adı,
    /// pencere başlığı yazılmaz.
    /// </summary>
    private static async void Confirm(IntPtr window, IntPtr target)
    {
        await Task.Delay(300);
        if (IsIconic(window))
        {
            const int sysCommand = 0x0112, restore = 0xF120;
            PostMessage(window, sysCommand, new IntPtr(restore), IntPtr.Zero);
            await Task.Delay(250);
            SetForegroundWindow(target);
            if (GetForegroundWindow() != target) SwitchToThisWindow(target, true);
        }

        await Task.Delay(400);
        var front = GetForegroundWindow();
        GetWindowThreadProcessId(target, out var wanted);
        GetWindowThreadProcessId(front, out var got);
        // Aynı programın başka penceresi öndeyse (iletişim kutusu gibi) sorun yoktur.
        if (wanted == 0 || (!IsIconic(window) && (front == target || wanted == got))) return;
        Logger.Error($"Dock: pencere öne gelmedi ({ProcessName(wanted)}; öndeki: {ProcessName(got)}; " +
                     $"küçük={IsIconic(window)}, yanıt vermiyor={IsHungAppWindow(target)})");
    }

    private static string ProcessName(uint id)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById((int)id);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return "?";
        }
    }

    /// <summary>Küçük görüntüleri kartlardaki alanlara yerleştirir (fiziksel piksel).</summary>
    private void Arrange()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || PresentationSource.FromVisual(this) is not { } source) return;
        double scale = source.CompositionTarget.TransformToDevice.M11;

        var area = Forms.Screen.FromPoint(_anchor).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        if (_cards.Children.Count > 0)
        {
            double cardWidth = Math.Min(CardWidth, Math.Max(1, (area.Width / dpi.DpiScaleX - 12) / _cards.Children.Count));
            if (_cards.Children.OfType<Border>().Any(card => Math.Abs(card.Width - cardWidth) > .1))
            {
                foreach (var card in _cards.Children.OfType<Border>()) card.Width = cardWidth;
                return; // Yeni ölçümden sonra SizeChanged yerleşimi ve küçük görüntüleri günceller.
            }
        }
        DisplayLayout.Place(this, DisplayLayout.PopupPosition(area,
            new System.Drawing.Size((int)Math.Ceiling(ActualWidth * dpi.DpiScaleX),
                (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY)), _anchor, above: true));

        foreach (var card in _cards.Children.OfType<Border>())
        {
            var slot = (Border)((StackPanel)card.Child).Children[1];
            var window = (IntPtr)slot.Tag;
            var existing = _thumbnails.FirstOrDefault(t => t.Source == window);
            var thumbnail = existing.Thumbnail;
            if (thumbnail == IntPtr.Zero)
            {
                if (DwmRegisterThumbnail(handle, window, out thumbnail) != 0) continue;
                _thumbnails.Add((window, slot, thumbnail));
            }
            if (DwmQueryThumbnailSourceSize(thumbnail, out var size) != 0 || size.Width <= 0 || size.Height <= 0) continue;

            var origin = slot.TranslatePoint(new Point(0, 0), this);
            double fit = Math.Min(slot.ActualWidth / size.Width, slot.ActualHeight / size.Height);
            double width = size.Width * fit, height = size.Height * fit;
            double x = origin.X + (slot.ActualWidth - width) / 2, y = origin.Y + (slot.ActualHeight - height) / 2;
            var properties = new ThumbnailProperties
            {
                Flags = 0x1 | 0x8, // Hedef dikdörtgen + görünür
                Destination = new Rect32
                {
                    Left = (int)(x * scale), Top = (int)(y * scale),
                    Right = (int)((x + width) * scale), Bottom = (int)((y + height) * scale),
                },
                Visible = 1,
            };
            DwmUpdateThumbnailProperties(thumbnail, ref properties);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Size32
    {
        public int Width, Height;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct ThumbnailProperties
    {
        public int Flags;
        public Rect32 Destination, Source;
        public byte Opacity;
        public int Visible, SourceClientAreaOnly;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
    [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out Size32 size);
    [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref ThumbnailProperties properties);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr window);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint attach, uint to, bool on);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr processId);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern void SwitchToThisWindow(IntPtr window, bool altTab);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
}

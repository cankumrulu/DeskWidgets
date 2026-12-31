using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Ekran görüntüsü paneli: yakala, son görüntülere göz at, kopyala, aç, JPG'ye çevir, rafa at.</summary>
public sealed class ScreenView : UserControl
{
    private const int MaxShown = 12;

    private readonly WidgetManager _manager;
    private readonly WrapPanel _tiles = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock _status = new() { FontSize = 11, Opacity = 0.7, Margin = new Thickness(2, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private Point _pressed;
    private string? _pressedPath;
    private bool _capturing;

    public event Action? CloseRequested;

    /// <summary>Yakalama başlarken true, bitince false: barındıran pencere kendini gizleyip geri getirir.</summary>
    public event Action<bool>? Capturing;

    public ScreenView(WidgetManager manager, bool showClose)
    {
        _manager = manager;
        Width = 600;

        var title = new TextBlock { Text = L.T("Ekran görüntüleri"), FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        var close = IconButton("", L.T("Kapat"), 28, () => CloseRequested?.Invoke());
        close.Visibility = showClose ? Visibility.Visible : Visibility.Collapsed;
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(close, 1);
        header.Children.Add(title);
        header.Children.Add(close);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        actions.Children.Add(ActionButton("", L.T("Alan seç"), L.T("Ekrandan bir bölge seç"), () => Capture(ScreenTools.CaptureAsync)));
        actions.Children.Add(ActionButton("", L.T("Tüm ekran"), L.T("Bulunduğun ekranın tamamını al"), () => Capture(ScreenTools.FullScreenAsync)));
        actions.Children.Add(ActionButton("", L.T("Yazıyı oku"), L.T("Seçilen bölgedeki metni kopyala"), () => Capture(ScreenTools.ReadTextAsync)));
        actions.Children.Add(ActionButton("", L.T("Klasör"), L.T("Resimler\\DeskWidgets klasörünü aç"), ScreenTools.OpenFolder));

        var scroll = new ScrollViewer { Content = _tiles, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var panel = new StackPanel();
        panel.Children.Add(header);
        panel.Children.Add(actions);
        panel.Children.Add(scroll);
        panel.Children.Add(_status);
        Content = panel;

        Loaded += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Panel yakalama sırasında ekrandan çekilir, bitince yenilenip geri gelir.</summary>
    private async void Capture(Func<Task> capture)
    {
        if (_capturing) return;
        _capturing = true;
        Capturing?.Invoke(true);
        await Task.Delay(250);
        try
        {
            await capture();
        }
        finally
        {
            _capturing = false;
            Refresh();
            Capturing?.Invoke(false);
        }
    }

    private void Refresh()
    {
        _tiles.Children.Clear();
        var files = RecentFiles();
        if (files.Count == 0)
        {
            _tiles.Children.Add(new TextBlock
            {
                Text = L.T("Henüz ekran görüntüsü yok. Alan seç.") + (Core.Shortcuts.Text(Core.Shortcuts.Capture) is { Length: > 0 } keys ? L.F($" Kısayol: {keys}") : ""),
                Opacity = 0.6, Margin = new Thickness(4, 14, 4, 14),
            });
            return;
        }
        foreach (var path in files) _tiles.Children.Add(Tile(path));
    }

    private static List<string> RecentFiles()
    {
        if (!Directory.Exists(ScreenTools.Folder)) return new List<string>();
        return new DirectoryInfo(ScreenTools.Folder).EnumerateFiles()
            .Where(f => f.Extension.ToLowerInvariant() is ".png" or ".jpg")
            .OrderByDescending(f => f.LastWriteTime).Take(MaxShown).Select(f => f.FullName).ToList();
    }

    private FrameworkElement Tile(string path)
    {
        var image = new Image { Width = 136, Height = 86, Stretch = Stretch.UniformToFill, Source = Thumbnail(path) };
        var frame = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = image, Background = (Brush)Application.Current.FindResource("SubtleFill"), Width = 136, Height = 86 };
        frame.Clip = new RectangleGeometry(new Rect(0, 0, 136, 86), 8, 8);

        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4), Visibility = Visibility.Collapsed };
        bar.Children.Add(Mini("", L.T("Panoya kopyala"), () => CopyToClipboard(path)));
        bar.Children.Add(Mini("", L.T("Aç"), () => Open(path)));
        bar.Children.Add(Mini("", L.T("Klasörde göster"), () => Reveal(path)));
        bar.Children.Add(Mini("", L.T("JPG olarak kaydet"), () => ConvertToJpeg(path), glyphText: "JPG"));
        bar.Children.Add(Mini("", L.T("Rafa ekle"), () =>
        {
            ShelfWindow.Add(_manager, new[] { path });
            _status.Text = L.T("Rafa eklendi") + Core.Shortcuts.Inline(Core.Shortcuts.Shelf) + ".";
        }));

        var stack = new Grid { Width = 136, Height = 86 };
        stack.Children.Add(frame);
        stack.Children.Add(bar);

        var label = new TextBlock { Text = File.GetLastWriteTime(path).ToString("d MMM HH:mm", L.Culture), FontSize = 11, Opacity = 0.65, Margin = new Thickness(2, 3, 0, 0) };
        var tile = new StackPanel { Margin = new Thickness(0, 0, 10, 10), Background = Brushes.Transparent, ToolTip = Path.GetFileName(path) };
        tile.Children.Add(stack);
        tile.Children.Add(label);

        tile.MouseEnter += (_, _) => bar.Visibility = Visibility.Visible;
        tile.MouseLeave += (_, _) => bar.Visibility = Visibility.Collapsed;
        // Tek tık kopyalar, basılı tutup sürüklemek dosyayı başka yere bırakır.
        tile.MouseLeftButtonDown += (_, e) =>
        {
            _pressed = e.GetPosition(this);
            _pressedPath = path;
            e.Handled = true;
        };
        tile.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _pressedPath != path) return;
            var now = e.GetPosition(this);
            if (Math.Abs(now.X - _pressed.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(now.Y - _pressed.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _pressedPath = null;
            DragDrop.DoDragDrop(tile, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy);
        };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            if (_pressedPath != path) return;
            _pressedPath = null;
            if (e.ClickCount >= 2) Open(path);
            else CopyToClipboard(path);
        };
        return tile;
    }

    private static BitmapImage? Thumbnail(string path)
    {
        try
        {
            // OnLoad: dosyayı hemen okuyup bırakır, silinebilir/taşınabilir kalır.
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path);
            bitmap.DecodePixelWidth = 272;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException)
        {
            Logger.Error($"Önizleme açılamadı: {path}", ex);
            return null;
        }
    }

    private void CopyToClipboard(string path)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            Clipboard.SetImage(bitmap);
            _status.Text = L.T("Panoya kopyalandı.");
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or System.Runtime.InteropServices.ExternalException)
        {
            Logger.Error("Görüntü panoya kopyalanamadı", ex);
            _status.Text = L.T("Panoya kopyalanamadı.");
        }
    }

    private void ConvertToJpeg(string path)
    {
        var result = ScreenTools.SaveAsJpeg(path);
        _status.Text = result is null ? L.T("JPG'ye çevrilemedi.") : L.F($"Kaydedildi: {Path.GetFileName(result)}");
        Refresh();
    }

    private static void Open(string path) => Start(new ProcessStartInfo(path) { UseShellExecute = true });

    private static void Reveal(string path) => Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    private static void Start(ProcessStartInfo info)
    {
        try
        {
            Process.Start(info);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Logger.Error("Açılamadı", ex);
        }
    }

    private static Button IconButton(string glyph, string tip, double size, Action click)
    {
        var button = new Button { Content = glyph, ToolTip = tip, Style = (Style)Application.Current.FindResource("IconButton"), Width = size, Height = size, FontSize = 12 };
        button.Click += (_, _) => click();
        return button;
    }

    private static Button Mini(string glyph, string tip, Action click, string? glyphText = null)
    {
        var button = IconButton(glyph, tip, 26, click);
        button.Background = new SolidColorBrush(Color.FromArgb(0xC8, 0x14, 0x14, 0x18));
        button.Margin = new Thickness(2, 0, 2, 0);
        if (glyphText is not null)
        {
            button.Content = glyphText;
            button.FontFamily = new FontFamily("Segoe UI");
            button.FontSize = 9;
            button.FontWeight = FontWeights.Bold;
        }
        return button;
    }

    private static Button ActionButton(string glyph, string text, string tip, Action run)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var button = new Button { Content = content, ToolTip = tip, Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(0, 0, 6, 0) };
        button.Click += (_, _) => run();
        return button;
    }
}

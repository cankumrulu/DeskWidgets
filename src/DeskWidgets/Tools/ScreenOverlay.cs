using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Tools;

/// <summary>
/// Farenin bulunduğu ekranın donmuş görüntüsünü gösterir; bölge seçtirir ya da tek piksel tıklatır.
/// Sonuçlar görüntü pikseli cinsindendir. Esc ya da sağ tık vazgeçer.
/// </summary>
public sealed class ScreenOverlay : Window
{
    private readonly BitmapSource _shot;
    private readonly bool _pickColor;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent };
    private readonly Rectangle _selection = new()
    {
        Stroke = Brushes.White,
        StrokeThickness = 1.5,
        Fill = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
        Visibility = Visibility.Collapsed,
    };
    private readonly Border _label = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(230, 20, 20, 24)),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(10, 6, 10, 6),
    };
    private readonly TextBlock _labelText = new() { Foreground = Brushes.White, FontSize = 13 };
    private Point? _start;

    public Int32Rect? Region { get; private set; }
    public Color? PickedColor { get; private set; }

    public ScreenOverlay(BitmapSource shot, System.Drawing.Rectangle screen, bool pickColor)
    {
        _shot = shot;
        _pickColor = pickColor;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Cursor = Cursors.Cross;
        WindowStartupLocation = WindowStartupLocation.Manual;

        // WPF birimleri = piksel / sistem ölçeği.
        double scale = Forms.Screen.PrimaryScreen!.Bounds.Width / SystemParameters.PrimaryScreenWidth;
        Left = screen.Left / scale;
        Top = screen.Top / scale;
        Width = screen.Width / scale;
        Height = screen.Height / scale;

        _label.Child = _labelText;
        _labelText.Text = pickColor ? L.T("Rengini almak istediğin yere tıkla  ·  Esc: vazgeç")
                                    : L.T("Bölgeyi sürükleyerek seç  ·  Esc: vazgeç");
        Canvas.SetLeft(_label, 20);
        Canvas.SetTop(_label, 20);
        _canvas.Children.Add(_selection);
        _canvas.Children.Add(_label);

        var root = new Grid();
        root.Children.Add(new Image { Source = shot, Stretch = Stretch.Fill });
        if (!pickColor) root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)) });
        root.Children.Add(_canvas);
        Content = root;

        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        MouseRightButtonDown += (_, _) => Close();
        _canvas.MouseLeftButtonDown += OnDown;
        _canvas.MouseMove += OnMove;
        _canvas.MouseLeftButtonUp += OnUp;
        Loaded += (_, _) => Activate();
    }

    private Point ToPixel(Point point) => new(
        Math.Clamp(point.X * _shot.PixelWidth / _canvas.ActualWidth, 0, _shot.PixelWidth - 1),
        Math.Clamp(point.Y * _shot.PixelHeight / _canvas.ActualHeight, 0, _shot.PixelHeight - 1));

    public static Color ColorAt(BitmapSource image, int x, int y)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixel = new byte[4];
        converted.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromRgb(pixel[2], pixel[1], pixel[0]);
    }

    public static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        var point = e.GetPosition(_canvas);
        if (_pickColor)
        {
            var pixel = ToPixel(point);
            PickedColor = ColorAt(_shot, (int)pixel.X, (int)pixel.Y);
            Close();
            return;
        }
        _start = point;
        _selection.Visibility = Visibility.Visible;
        _canvas.CaptureMouse();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        var point = e.GetPosition(_canvas);
        if (_pickColor)
        {
            var pixel = ToPixel(point);
            var color = ColorAt(_shot, (int)pixel.X, (int)pixel.Y);
            _labelText.Text = L.F($"{Hex(color)}   ({color.R}, {color.G}, {color.B})");
            _label.BorderBrush = new SolidColorBrush(color);
            _label.BorderThickness = new Thickness(14, 0, 0, 0);
            Canvas.SetLeft(_label, Math.Min(point.X + 18, _canvas.ActualWidth - 180));
            Canvas.SetTop(_label, Math.Min(point.Y + 18, _canvas.ActualHeight - 40));
            return;
        }

        if (_start is not { } start) return;
        var rect = new Rect(start, point);
        Canvas.SetLeft(_selection, rect.X);
        Canvas.SetTop(_selection, rect.Y);
        _selection.Width = rect.Width;
        _selection.Height = rect.Height;
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_start is not { } start) return;
        _canvas.ReleaseMouseCapture();
        var a = ToPixel(start);
        var b = ToPixel(e.GetPosition(_canvas));
        var rect = new Rect(a, b);
        if (rect.Width >= 5 && rect.Height >= 5)
            Region = new Int32Rect((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height);
        Close();
    }
}

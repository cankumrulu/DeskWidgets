using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeskWidgets.Docking;
using DeskWidgets.Tools;

namespace DeskWidgets.Widgets.Robot;

/// <summary>
/// Robotun istasyondan çıkıp dosyaların üzerinden geçtiği gösteri. Her dosya robot üstüne gelince taşınır.
/// Tek bir tam ekran katman yerine küçük pencereler kullanılır; zayıf ekran kartında da akıcı kalır.
/// </summary>
public sealed class CleaningRun
{
    private const int MaxShown = 40;
    private const double Margin = 40; // Fırçalar gövdeden taşıyor.
    private const double Acceleration = 240, TurnRate = 130; // birim/sn², derece/sn

    private readonly DesktopTidier _tidier;
    private readonly List<Window> _windows = new();
    private VacuumArt _art = null!;
    private Window _robot = null!;
    private Point _position; // Robotun yere değen merkezi (ekran).
    private Vector _anchor;  // Pencerenin sol üstünden o merkeze uzaklık.
    private double _speed;

    public CleaningRun(DesktopTidier tidier) => _tidier = tidier;

    /// <param name="home">İstasyondaki robotun sol üst köşesi (WPF birimi).</param>
    /// <param name="scale">Robotun istasyondaki ölçeği.</param>
    public async Task<List<TidyMove>> RunAsync(List<TidyItem> items, Point home, double scale, double dpi, CancellationToken cancel)
    {
        var moves = new List<TidyMove>();
        _art = new VacuumArt { LayoutTransform = new ScaleTransform(scale, scale) };
        _anchor = new Vector(VacuumArt.Floor.X * scale + Margin, VacuumArt.Floor.Y * scale + Margin);
        var station = home + new Vector(VacuumArt.Floor.X * scale, VacuumArt.Floor.Y * scale);
        _robot = Overlay(new Border { Padding = new Thickness(Margin), Child = _art }, station - _anchor);
        _position = station;
        // Saniyede birim. Çok dosya varsa gösteri uzamasın diye biraz hızlanır.
        _speed = Math.Min(280, 170 + Math.Max(0, items.Count - 8) * 6);
        try
        {
            var crumbs = Crumbs(items.Take(MaxShown).ToList(), dpi);
            _robot.Show(); // Kırıntılardan sonra açılır ki üstlerinden geçsin.
            _art.SetRunning(true);
            await Task.Delay(700, cancel); // Fırçalar ve lazer dönmeye başlasın.

            // Gerçek süpürge gibi: önce istasyondan düz ileri çıkar.
            var doorway = new Point(station.X, Math.Min(station.Y + 90, SystemParameters.WorkArea.Bottom - 50));
            await DriveAsync(doorway, cancel);

            while (crumbs.Count > 0)
            {
                // Sıradaki: en yakındaki dosya.
                var next = crumbs.MinBy(c => (c.Center - _position).LengthSquared)!;
                crumbs.Remove(next);
                await TurnAsync(HeadingTo(next.Center), cancel);
                bool taken = false;
                await DriveAsync(next.Center, cancel, at =>
                {
                    // Ön kısmı dosyaya değince içine çeker, durmadan üstünden geçer.
                    if (taken || (next.Center - at).Length > 45 * scale) return;
                    taken = true;
                    _tidier.Move(next.Item, moves);
                    Swallow(next.Window);
                });
                await Task.Delay(250, cancel);
            }

            // Eve: istasyonun önüne gel, sırtını dön, geri geri yanaş.
            await TurnAsync(HeadingTo(doorway), cancel);
            await DriveAsync(doorway, cancel);
            await TurnAsync(90, cancel);
            await Task.Delay(200, cancel);
            await DriveAsync(station, cancel, pace: 0.45);
            foreach (var item in items.Skip(MaxShown)) _tidier.Move(item, moves);
        }
        catch (OperationCanceledException)
        {
            // Widget kapatıldı: kalan dosyalar yerinde kalır.
        }
        finally
        {
            foreach (var window in _windows.ToList()) window.Close();
            _windows.Clear();
        }
        return moves;
    }

    private sealed record Crumb(TidyItem Item, Window Window, Point Center);

    /// <summary>Her dosyayı masaüstündeki yerinde, yeri okunamıyorsa ekrana serpiştirilmiş olarak gösterir.</summary>
    private List<Crumb> Crumbs(List<TidyItem> items, double dpi)
    {
        var positions = DesktopIcons.Positions();
        var area = SystemParameters.WorkArea;
        var random = new Random();
        var crumbs = new List<Crumb>();
        int columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(items.Count * 2.0)));
        int rows = Math.Max(1, (int)Math.Ceiling(items.Count / (double)columns));
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            Point corner;
            if (positions.TryGetValue(item.Path, out var icon))
                corner = new Point(icon.X / dpi - 16, icon.Y / dpi); // Kopya gerçek ikonun üstüne otursun.
            else
                corner = new Point(
                    area.Left + area.Width * 0.18 + (i % columns + random.NextDouble() * 0.5) * area.Width * 0.62 / columns,
                    area.Top + area.Height * 0.14 + (i / columns + random.NextDouble() * 0.5) * area.Height * 0.6 / rows);

            var stack = new StackPanel { Width = 80, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1) };
            stack.Children.Add(new Image { Source = ShellIcon.Fit(ShellIcon.Get(item.Path), 42), Width = 42, Height = 42 });
            stack.Children.Add(new TextBlock
            {
                Text = Path.GetFileName(item.Path), Foreground = Brushes.White, FontSize = 11,
                TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1 },
            });
            var window = Overlay(stack, corner);
            window.Show();
            crumbs.Add(new Crumb(item, window, new Point(corner.X + 40, corner.Y + 28)));
        }
        return crumbs;
    }

    /// <summary>Tıklamayı geçiren, odak almayan, içeriği kadar küçük saydam pencere.</summary>
    private Window Overlay(FrameworkElement content, Point corner)
    {
        var window = new Window
        {
            Content = content, Left = corner.X, Top = corner.Y, SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
            Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false, Topmost = true,
            Title = L.T("DeskWidgets Robot"),
        };
        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x20 | 0x80 | 0x08000000);
        };
        _windows.Add(window);
        return window;
    }

    /// <summary>Ekrandaki bir noktaya bakmak için gereken yön (yer düzlemi ekranda basık görünür).</summary>
    private double HeadingTo(Point target) =>
        Math.Atan2((target.Y - _position.Y) / VacuumArt.Squash, target.X - _position.X) * 180 / Math.PI;

    /// <summary>Olduğu yerde, kısa taraftan döner.</summary>
    private async Task TurnAsync(double heading, CancellationToken cancel)
    {
        double from = _art.Heading, delta = (heading - from) % 360;
        if (delta > 180) delta -= 360;
        if (delta < -180) delta += 360;
        if (Math.Abs(delta) < 2) return;

        await AnimateAsync(0.2 + Math.Abs(delta) / TurnRate, t => _art.Heading = from + delta * t * t * (3 - 2 * t), cancel);
    }

    /// <summary>Düz çizgide: hızlanır, sabit hızla gider, yavaşlayıp durur. Yön değiştirmez.</summary>
    private async Task DriveAsync(Point to, CancellationToken cancel, Action<Point>? moved = null, double pace = 1)
    {
        var from = _position;
        double distance = (to - from).Length;
        if (distance < 1) return;

        double top = Math.Min(_speed * pace, Math.Sqrt(distance * Acceleration));
        double ramp = top / Acceleration, duration = distance / top + ramp;
        await AnimateAsync(duration, t =>
        {
            double time = t * duration, left = duration - time;
            double travelled = time < ramp ? Acceleration * time * time / 2
                : left < ramp ? distance - Acceleration * left * left / 2
                : top * (time - ramp / 2);
            _position = from + (to - from) * (travelled / distance);
            _robot.Left = _position.X - _anchor.X;
            _robot.Top = _position.Y - _anchor.Y;
            moved?.Invoke(_position);
        }, cancel);
    }

    private static async Task AnimateAsync(double seconds, Action<double> step, CancellationToken cancel)
    {
        var clock = Stopwatch.StartNew();
        double t;
        do
        {
            await Task.Delay(15, cancel); // ~60 kare; arada uygulamanın geri kalanı da çalışır.
            t = Math.Min(1, clock.Elapsed.TotalSeconds / seconds);
            step(t);
        }
        while (t < 1);
    }

    /// <summary>Dosya küçülüp robotun içine çekilir.</summary>
    private static void Swallow(Window crumb)
    {
        var content = (FrameworkElement)crumb.Content;
        var shrink = new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseIn } };
        shrink.Completed += (_, _) => crumb.Hide();
        content.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
        content.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
}

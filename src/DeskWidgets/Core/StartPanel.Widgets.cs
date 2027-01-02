using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.NowPlaying;
using DeskWidgets.Widgets.SystemMonitor;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

/// <summary>Başlat panelinin sağ sütunu (saat, takvim, medya, sistem, ajanda), hızlı araçları ve buzlu cam zemini.</summary>
public sealed partial class StartPanel
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly SystemStats _stats = new();
    private readonly Border _media = new();
    private readonly TextBlock _greeting = new() { FontSize = 22, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _clock = new() { Text = DateTime.Now.ToString("HH:mm"), FontSize = 36, FontWeight = FontWeights.Light, VerticalAlignment = VerticalAlignment.Center };
    private readonly Image _backdrop = new() { Stretch = Stretch.Fill };
    private readonly Border _tint = new();
    private BitmapSource? _screen;
    private MediaService? _player;
    private TextBlock? _cpu, _ram;
    private ProgressBar? _cpuBar, _ramBar;
    private DateTime _month = DateTime.Today, _day = DateTime.Today;

    public static string Greeting(int hour) => hour switch
    {
        >= 5 and < 12 => L.T("Günaydın"),
        >= 12 and < 18 => L.T("İyi günler"),
        >= 18 and < 23 => L.T("İyi akşamlar"),
        _ => L.T("İyi geceler"),
    };

    /// <summary>Ayın takvim ızgarası: pazartesiyle başlayan 6 hafta.</summary>
    public static IReadOnlyList<DateTime> MonthGrid(DateTime month)
    {
        var first = new DateTime(month.Year, month.Month, 1);
        var start = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        return Enumerable.Range(0, 42).Select(i => start.AddDays(i)).ToList();
    }

    private double Radius => Look.Corners switch { 0 => 4, 2 => 18, _ => 10 };

    // ---- Zemin ----

    /// <summary>Panel açılmadan önce ekranın kopyasını alır; buzlu cam bundan üretilir, hiçbir yere kaydedilmez.</summary>
    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool StretchBlt(IntPtr dest, int x, int y, int width, int height,
        IntPtr source, int sx, int sy, int sw, int sh, uint operation);

    private static BitmapSource? CaptureScreen()
    {
        try
        {
            // Küçültmeyi ekran kopyası sırasında yap. Tam çözünürlükte bitmap oluşturma.
            var bounds = Forms.Screen.PrimaryScreen!.Bounds;
            int w = Math.Max(1, bounds.Width / 8), h = Math.Max(1, bounds.Height / 8);
            using var small = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using var desktop = System.Drawing.Graphics.FromHwnd(IntPtr.Zero);
            using (var graphics = System.Drawing.Graphics.FromImage(small))
            {
                var src = desktop.GetHdc();
                try
                {
                    var dst = graphics.GetHdc();
                    try
                    {
                        if (!StretchBlt(dst, 0, 0, w, h, src, 0, 0, bounds.Width, bounds.Height, 0x00CC0020)) return null;
                    }
                    finally { graphics.ReleaseHdc(dst); }
                }
                finally { desktop.ReleaseHdc(src); }
            }
            var bits = small.LockBits(new System.Drawing.Rectangle(0, 0, w, h),
                System.Drawing.Imaging.ImageLockMode.ReadOnly, small.PixelFormat);
            try
            {
                var copy = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, bits.Scan0, h * bits.Stride, bits.Stride);
                copy.Freeze();
                return copy;
            }
            finally { small.UnlockBits(bits); }
        }
        catch (Exception ex)
        {
            Logger.Error("Buzlu cam zemini alınamadı", ex);
            return null;
        }
    }

    /// <summary>Panelin arkasına düşen parçayı yerleştirir.</summary>
    private async void LoadBackdrop()
    {
        // SRCCOPY (CAPTUREBLT olmadan) katmanlı Başlat penceresini dışarıda bırakır.
        var screen = await Task.Run(CaptureScreen);
        await Dispatcher.InvokeAsync(() =>
        {
            if (_closing || Look.Glass == 0) return;
            _screen = screen;
            PlaceBackdrop();
        });
    }

    private int _backdropVersion;
    private async void PlaceBackdrop()
    {
        int version = ++_backdropVersion;
        _backdrop.Source = null;
        if (_screen is null || Look.Glass == 0) return;
        double sx = _screen.PixelWidth / SystemParameters.PrimaryScreenWidth, sy = _screen.PixelHeight / SystemParameters.PrimaryScreenHeight;
        // Kartın pencere içindeki 12 birimlik gölge payı düşülür.
        int x = Math.Clamp((int)((Left + 12) * sx), 0, _screen.PixelWidth - 1), y = Math.Clamp((int)((Top + 12) * sy), 0, _screen.PixelHeight - 1);
        int w = Math.Clamp((int)((Width - 24) * sx), 1, _screen.PixelWidth - x), h = Math.Clamp((int)((Height - 24) * sy), 1, _screen.PixelHeight - y);
        var screen = _screen;
        try
        {
            var blurred = await Task.Run(() => Blur(new CroppedBitmap(screen, new Int32Rect(x, y, w, h))));
            await Dispatcher.InvokeAsync(() =>
            {
                if (!_closing && version == _backdropVersion) _backdrop.Source = blurred;
            });
        }
        catch (Exception ex) { Logger.Error("Başlat cam efekti", ex); }
    }

    /// <summary>Küçük zemin kopyasını bir kez bulanıklaştırır; canlı BlurEffect her karede yeniden hesaplanırdı.</summary>
    private static BitmapSource Blur(BitmapSource source)
    {
        var bitmap = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
        int w = bitmap.PixelWidth, h = bitmap.PixelHeight;
        var from = new byte[w * h * 4];
        var to = new byte[from.Length];
        bitmap.CopyPixels(from, w * 4, 0);
        const int radius = 2;
        for (int pass = 0; pass < 6; pass++)
        {
            bool across = pass % 2 == 0;
            int lines = across ? h : w, length = across ? w : h, step = across ? 4 : w * 4, stride = across ? w * 4 : 4;
            for (int line = 0; line < lines; line++)
            for (int i = 0; i < length; i++)
            {
                int b = 0, g = 0, r = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int at = line * stride + Math.Clamp(i + k, 0, length - 1) * step;
                    b += from[at];
                    g += from[at + 1];
                    r += from[at + 2];
                }
                int o = line * stride + i * step;
                (to[o], to[o + 1], to[o + 2]) = ((byte)(b / (2 * radius + 1)), (byte)(g / (2 * radius + 1)), (byte)(r / (2 * radius + 1)));
            }
            (from, to) = (to, from);
        }
        var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, from, w * 4);
        result.Freeze();
        return result;
    }

    // ---- Canlı parçalar ----

    private void StartLive()
    {
        _tick.Tick += (_, _) => Refresh();
        _tick.Start();
        Closed += (_, _) =>
        {
            _tick.Stop();
            _player?.Dispose();
        };
    }

    private void Refresh()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToString("HH:mm");
        if (_cpu is not null && _stats.ReadCpu() is double cpu) (_cpu.Text, _cpuBar!.Value) = ($"%{cpu:0}", cpu);
        if (_ram is not null && SystemStats.ReadMemory() is var (used, total) && total > 0)
            (_ram.Text, _ramBar!.Value) = ($"{used / 1073741824.0:0.0} / {total / 1073741824.0:0.0} GB", 100.0 * used / total);
    }

    private async Task StartMediaAsync()
    {
        try
        {
            _player = new MediaService();
            _player.Changed += () => Dispatcher.BeginInvoke(() => _ = ShowMediaAsync());
            await _player.InitAsync();
            await ShowMediaAsync();
        }
        catch (Exception ex)
        {
            Logger.Error("Başlat panelinde medya okunamadı", ex);
        }
    }

    private async Task ShowMediaAsync()
    {
        var track = _player is null ? null : await _player.GetSnapshotAsync();
        if (_closing) return;
        if (track is null)
        {
            _media.Child = null;
            _media.Visibility = Visibility.Collapsed;
            return;
        }

        var panel = new StackPanel();
        var head = new DockPanel();
        if (track.Art is not null)
        {
            var art = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 10, 0), Background = new ImageBrush(track.Art) { Stretch = Stretch.UniformToFill } };
            DockPanel.SetDock(art, Dock.Left);
            head.Children.Add(art);
        }
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = track.Title, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = track.Artist, FontSize = 11, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis });
        head.Children.Add(text);
        panel.Children.Add(head);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        void Control(string glyph, string tip, Func<Task> action)
        {
            var button = new Button { Content = glyph, ToolTip = tip, Width = 38, Height = 30, FontSize = 13, Style = (Style)Application.Current.FindResource("IconButton") };
            button.Click += async (_, _) => await action();
            controls.Children.Add(button);
        }
        Control("\uE892", "Önceki", () => _player!.PreviousAsync());
        Control(track.IsPlaying ? "\uE769" : "\uE768", track.IsPlaying ? "Duraklat" : "Çal", () => _player!.TogglePlayPauseAsync());
        Control("\uE893", "Sonraki", () => _player!.NextAsync());
        panel.Children.Add(controls);

        _media.Child = panel;
        _media.Visibility = Visibility.Visible;
    }

    // ---- Sağ sütun ----

    private FrameworkElement? Side()
    {
        var look = Look;
        var panel = new StackPanel();
        _cpu = _ram = null;

        if (look.Calendar) panel.Children.Add(SideSection(Month()));
        if (look.Media)
        {
            // Aynı öğe yeniden çizimlerde taşınır; önce eski yerinden ayrılır.
            if (_media.Parent is Border old) old.Child = null;
            var section = SideSection(_media);
            section.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(Visibility)) { Source = _media });
            if (_media.Child is null) _media.Visibility = Visibility.Collapsed;
            panel.Children.Add(section);
        }
        if (look.System) panel.Children.Add(SideSection(SystemCard()));
        if (look.Agenda) panel.Children.Add(SideSection(Agenda()));
        Refresh();
        if (panel.Children.Count == 0) return null;
        // Son bölümün altında ayraç çizgisi kalmasın.
        ((Border)panel.Children[^1]).BorderThickness = new Thickness(0);
        return new Border
        {
            Child = Scroll(panel), CornerRadius = new CornerRadius(Radius + 4), Padding = new Thickness(14, 4, 8, 4),
            Background = ThemeService.Tone("#17000000"), VerticalAlignment = VerticalAlignment.Stretch,
            BorderBrush = ThemeService.Tone("#23FFFFFF"), BorderThickness = new Thickness(1),
        };
    }

    private static Border SideSection(UIElement content) => new()
    {
        Child = content, Padding = new Thickness(0, 10, 4, 12),
        BorderBrush = ThemeService.Tone("#18FFFFFF"), BorderThickness = new Thickness(0, 0, 0, 1),
    };

    private FrameworkElement SystemCard()
    {
        var panel = new StackPanel();
        (TextBlock, ProgressBar) Meter(string title)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 3) };
            var value = new TextBlock { FontSize = 11.5, Opacity = 0.7 };
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(new TextBlock { Text = title, FontSize = 11.5 });
            var bar = new ProgressBar { Height = 4, Maximum = 100, BorderThickness = new Thickness(0), Background = ThemeService.Tone("#22FFFFFF"), Margin = new Thickness(0, 0, 0, 5) };
            bar.SetResourceReference(Control.ForegroundProperty, "Accent");
            panel.Children.Add(row);
            panel.Children.Add(bar);
            return (value, bar);
        }
        (_cpu, _cpuBar) = Meter("İşlemci");
        (_ram, _ramBar) = Meter("Bellek");
        var power = Forms.SystemInformation.PowerStatus;
        if (!power.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery) && power.BatteryLifePercent <= 1)
            panel.Children.Add(new TextBlock { Text = L.F($"Pil %{power.BatteryLifePercent * 100:0}") + (power.PowerLineStatus == Forms.PowerLineStatus.Online ? L.T("  ·  şarjda") : ""), FontSize = 11.5, Opacity = 0.7 });
        return panel;
    }

    private FrameworkElement Month()
    {
        var panel = new StackPanel();
        var header = new DockPanel();
        void Arrow(string glyph, int step)
        {
            var button = new Button { Content = new TextBlock { Text = glyph, FontSize = 14 }, Width = 24, Height = 22, Style = FlatStyle, HorizontalContentAlignment = HorizontalAlignment.Center };
            button.Click += (_, _) => { _month = _month.AddMonths(step); Render(); };
            DockPanel.SetDock(button, Dock.Right);
            header.Children.Add(button);
        }
        Arrow("›", 1);
        Arrow("‹", -1);
        header.Children.Add(Heading(_month.ToString("MMMM yyyy", Tr)));
        panel.Children.Add(header);

        var grid = new UniformGrid { Columns = 7, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var name in L.Language == "en" ? new[] { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" } : new[] { "Pt", "Sa", "Ça", "Pe", "Cu", "Ct", "Pz" })
            grid.Children.Add(new TextBlock { Text = name, FontSize = 10, Opacity = 0.45, TextAlignment = TextAlignment.Center });

        var busy = _manager!.Settings.Reminders.Select(r => r.When.Date).ToHashSet();
        foreach (var date in MonthGrid(_month))
        {
            var cell = new StackPanel();
            cell.Children.Add(new TextBlock { Text = date.Day.ToString(), FontSize = 11, TextAlignment = TextAlignment.Center, Opacity = date.Month == _month.Month ? 1 : 0.3 });
            // Olayı ya da hatırlatıcısı olan günün altında nokta.
            bool marked = busy.Contains(date) || CalendarFeed.On(date).Any();
            cell.Children.Add(new TextBlock { Text = "•", FontSize = 8, LineHeight = 7, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextAlignment = TextAlignment.Center, Opacity = marked ? 0.9 : 0 });
            var button = new Button { Content = cell, Style = FlatStyle, Height = 24, Width = 26, HorizontalContentAlignment = HorizontalAlignment.Center };
            // Bugün vurgu rengiyle, seçilen gün hafif zeminle belli olur.
            if (date == DateTime.Today)
            {
                button.SetResourceReference(Control.BackgroundProperty, "Accent");
                cell.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "OnAccent");
            }
            else if (date == _day) button.Background = ThemeService.Tone("#2CFFFFFF");
            button.Click += (_, _) => { _day = date; _month = date; Render(); };
            grid.Children.Add(button);
        }
        panel.Children.Add(grid);
        return panel;
    }

    private FrameworkElement Agenda()
    {
        var now = DateTime.Now;
        var day = Look.Calendar ? _day : now.Date;
        bool today = day == now.Date;
        var panel = new StackPanel();
        var header = new DockPanel();
        var open = Link(L.T("Aç  ›"), () => Run(() => IslandWindow.Toggle("calendar")));
        open.ToolTip = L.T("Takvimi aç");
        DockPanel.SetDock(open, Dock.Right);
        header.Children.Add(open);
        header.Children.Add(Heading(today ? L.T("Ajanda") : day.ToString("d MMMM, dddd", Tr)));
        panel.Children.Add(header);

        var lines = CalendarFeed.On(day)
            .Where(e => !today || e.AllDay || e.End > now)
            .Select(e => (When: e.AllDay ? day : e.Start, Time: e.AllDay ? "Tüm gün" : e.Start.ToString("HH:mm"), e.Title))
            .Concat(_manager!.Settings.Reminders
                .Where(r => today ? r.When >= now && r.When < day.AddDays(2) : r.When.Date == day)
                .Select(r => (r.When, Time: (today && r.When.Date != day ? "yarın " : "") + r.When.ToString("HH:mm"), Title: r.Text)))
            .OrderBy(x => x.When).Take(5).ToList();
        foreach (var line in lines)
        {
            panel.Children.Add(new TextBlock { Text = line.Time, FontSize = 11, Opacity = 0.6, Margin = new Thickness(0, 5, 0, 0) });
            panel.Children.Add(new TextBlock { Text = line.Title, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
        }
        if (lines.Count == 0) panel.Children.Add(Hint(today ? L.T("Bugün için bir şey yok.") : L.T("Bu günde bir şey yok.")));
        if (lines.Count == 0 && today && Look.AgendaSummary && Summary(now) is { } summary) panel.Children.Add(Hint(summary));
        return panel;
    }

    /// <summary>Boş ajanda için: iki hafta içindeki ilk etkinlik, yoksa dizüstü pili.</summary>
    private string? Summary(DateTime now)
    {
        var ev = CalendarFeed.Next(now, TimeSpan.FromDays(14));
        var reminder = _manager!.Settings.Reminders.Where(r => r.When > now).MinBy(r => r.When);
        if (ev != null && (reminder == null || ev.Start <= reminder.When)) return L.F($"Sıradaki: {ev.Start:d MMM HH:mm} · {ev.Title}");
        if (reminder != null) return L.F($"Sıradaki: {reminder.When:d MMM HH:mm} · {reminder.Text}");
        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        return Look.System || power.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) ? null
            : L.F($"Pil %{power.BatteryLifePercent * 100:F0}");
    }

    // ---- Hızlı araçlar ----

    private FrameworkElement QuickTools()
    {
        var row = new UniformGrid { Rows = 1 };
        void Tool(string glyph, string title, Action action)
        {
            var circle = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(15),
                BorderBrush = ThemeService.Tone("#36FFFFFF"), BorderThickness = new Thickness(1),
                Background = ThemeService.Tone("#1AFFFFFF"), Child = Glyph(glyph, 17), HorizontalAlignment = HorizontalAlignment.Center };
            var stack = new StackPanel();
            stack.Children.Add(circle);
            stack.Children.Add(new TextBlock { Text = title, FontSize = 10.5, Opacity = 0.7, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 0) });
            var button = new Button { Content = stack, ToolTip = title, Style = FlatStyle, Padding = new Thickness(2, 6, 2, 6), HorizontalContentAlignment = HorizontalAlignment.Center };
            // Panel ekrandan çekildikten sonra çalışsın; görüntü araçları paneli yakalamasın.
            button.Click += (_, _) => Run(() => After(TimeSpan.FromMilliseconds(220), action));
            row.Children.Add(button);
        }
        Tool("\uE722", L.T("Görüntü al"), () => _ = ScreenTools.CaptureAsync());
        Tool("\uE8D2", L.T("Yazı oku"), () => _ = ScreenTools.ReadTextAsync());
        Tool("\uEF3C", L.T("Renk seç"), () => _ = ScreenTools.PickColorAsync());
        Tool("\uE77F", L.T("Pano"), () => IslandWindow.Toggle("clipboard"));
        Tool("\uE896", L.T("İndirici"), () => DownloadWindow.Open(_manager!));
        Tool("\uE8F1", L.T("Raf"), () => ShelfWindow.Toggle(_manager!));
        Tool("\uE9E9", L.T("Denetim"), () => IslandWindow.Toggle("control"));
        return row;
    }

    private static void After(TimeSpan delay, Action action)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            action();
        };
        timer.Start();
    }
}

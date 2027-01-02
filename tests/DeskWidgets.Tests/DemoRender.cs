using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Docking;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.Clock;
using DeskWidgets.Widgets.Note;
using DeskWidgets.Widgets.NowPlaying;
using DeskWidgets.Widgets.SystemMonitor;
using DeskWidgets.Widgets.Todo;
using DeskWidgets.Widgets.Weather;
using L = DeskWidgets.Core.Localization;
using IOPath = System.IO.Path;

/// <summary>
/// README'deki tanıtım animasyonunun karelerini gerçek WPF bileşenleriyle, örnek veriyle çizer:
///   DeskWidgets.Tests --demo tr|en &lt;klasör&gt;
/// Kullanıcı ayarları okunmaz, çalışan uygulamalar taranmaz.
/// </summary>
internal static class DemoRender
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int Fps = 12, Act = 3 * Fps;

    internal static void Run(string language, string output)
    {
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() => { try { Draw(language, output); } catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); error?.Throw();
    }

    private static void Draw(string language, string output)
    {
        bool en = language == "en";
        string T(string tr, string english) => en ? english : tr;
        var culture = CultureInfo.GetCultureInfo(en ? "en-GB" : "tr-TR");
        var now = new DateTime(2027, 1, 14, 14, 30, 0);
        L.Use(language);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });

        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        DockItem Pin(string title, string file) => new(title, IOPath.Combine(windows, file)) { Renamed = true };
        var settings = new AppSettings
        {
            Language = language, FirstRunDone = true, TourDone = true, AutoSettingsBackup = false, DockAutoHide = false, ThemeStyle = "crystal-obsidian",
            HiddenBarItems = new() { "weather", "claude", "codex", "tools", "screen", "battery" },
            DockItems = new()
            {
                Pin(T("Dosya Gezgini", "File Explorer"), "explorer.exe"), Pin(T("Not Defteri", "Notepad"), @"System32\notepad.exe"),
                Pin(T("Görev Yöneticisi", "Task Manager"), @"System32\Taskmgr.exe"), Pin("PowerShell", @"System32\WindowsPowerShell\v1.0\powershell.exe"),
                Pin(T("Denetim Masası", "Control Panel"), @"System32\control.exe"),
            },
        };
        ThemeService.Apply(settings);
        var manager = new WidgetManager(settings, _ => { });
        using var assistant = new AssistantService(manager);

        // ---- Üst çubuk: bir kez normal, bir kez odak görünümünde çizilir. ----
        var bar = new TopBarWindow(manager, assistant, () => { });
        bar.Show(); Pump(500);
        ((AppBar)Field(bar, "_appBar")).Dispose();
        var barTimer = (DispatcherTimer)Field(bar, "_timer");
        BitmapSource BarImage()
        {
            barTimer.Stop();
            bar.Visibility = Visibility.Visible;
            bar.Width = 1600; Pump(250); barTimer.Stop();
            ((TextBlock)Field(bar, "_app")).Text = T("Masaüstü", "Desktop");
            ((TextBlock)Field(bar, "_title")).Text = T("Örnek çalışma alanı", "Sample workspace");
            ((TextBlock)Field(bar, "_song")).Text = "Afterglow — Mira Vale";
            // Öndeki gerçek uygulamanın simgesi görünmesin.
            ((FrameworkElement)Field(bar, "_appIcon")).Visibility = Visibility.Collapsed;
            bar.SetLoad(18, 34);
            Call(bar, "UpdateResponsiveLayout");
            ((Button)Field(bar, "_clock")).Content = now.ToString("d MMM ddd   HH:mm", culture);
            bar.UpdateLayout();
            return Snapshot((FrameworkElement)bar.Content, bar.ActualWidth, bar.ActualHeight);
        }
        var normalBar = BarImage();
        FocusMode.Start(); Pump(700);
        var focusBar = BarImage();
        Call(bar, "TickTimerBubble"); Pump(300);
        var bubble = typeof(TopBarWindow).GetField("_bubble", Private)!.GetValue(bar);
        var bubbleView = bubble is Window popupWindow ? (FrameworkElement)popupWindow.Content : (FrameworkElement?)bubble;
        RenderTargetBitmap? ring = null;
        if (bubbleView is not null)
        {
            // Balon kayarak ve solarak gelir; durağan halini, konumundan bağımsız çiz.
            bubbleView.BeginAnimation(UIElement.OpacityProperty, null);
            bubbleView.Opacity = 1;
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
                dc.DrawRectangle(new VisualBrush(bubbleView), null, new Rect(0, 0, bubbleView.ActualWidth, bubbleView.ActualHeight));
            ring = new RenderTargetBitmap((int)bubbleView.ActualWidth, (int)bubbleView.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            ring.Render(drawing);
        }
        Console.WriteLine($"timer ring: {ring?.PixelWidth}x{ring?.PixelHeight}");
        FocusMode.Stop();
        bar.Close();

        // ---- Widget'lar ----
        var clock = new ClockWidget();
        ((TextBlock)clock.FindName("TimeText")).Text = "14:30";
        ((TextBlock)clock.FindName("DateText")).Text = now.ToString("d MMMM yyyy, dddd", culture);
        ((ProgressBar)clock.FindName("DayBar")).Value = 60;
        ((TextBlock)clock.FindName("WeekText")).Text = T("3. hafta", "Week 3");
        ((TextBlock)clock.FindName("DayText")).Text = T("Günün %60'ı", "60% of the day");

        var weather = new WeatherWidget();
        var days = Enumerable.Range(0, 4).Select(i => new DailyForecast(DateOnly.FromDateTime(now).AddDays(i), new[] { 0, 2, 63, 73 }[i], 14 - i, 9 - i)).ToList();
        typeof(WeatherWidget).GetMethod("Render", Private, new[] { typeof(string), typeof(WeatherData) })!
            .Invoke(weather, new object[] { T("Örnek şehir", "Sample city"), new WeatherData(12, 11, 70, 8, 1, true, days) });

        var system = new SystemWidget();
        void Text(string name, string value) => ((TextBlock)system.FindName(name)).Text = value;
        void Ring(string name, double value) => ((RingGauge)system.FindName(name)).Value = value;
        Text("CpuText", T("%18", "18%")); Ring("CpuRing", 18); Text("CpuTempText", "52 °C");
        Text("RamText", T("%34", "34%")); Ring("RamRing", 34); Text("RamDetailText", T("5,4 / 16 GB", "5.4 / 16 GB"));
        Text("GpuText", T("%7", "7%")); Ring("GpuRing", 7); Text("GpuTempText", "47 °C");
        ((ColumnDefinition)system.FindName("GpuSlot")).Width = new GridLength(1, GridUnitType.Star);

        void Graph(string name, params double[] values) => ((Polyline)system.FindName(name)).Points =
            new PointCollection(values.Select((v, i) => new Point(i * 286.0 / (values.Length - 1), 34 - v * .34)));
        Graph("CpuGraph", 12, 18, 15, 31, 24, 19, 42, 28, 17, 22, 16, 18);
        Graph("RamGraph", 33, 33, 34, 34, 35, 34, 34, 35, 34, 34, 34, 34);
        Text("DownText", T("↓ 2,4 MB/s", "↓ 2.4 MB/s")); Text("UpText", "↑ 310 KB/s");

        var art = new DrawingVisual();
        using (var dc = art.RenderOpen()) dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x1D, 0xB9, 0x54), Color.FromRgb(0x14, 0x24, 0x5C), 45), null, new Rect(0, 0, 96, 96));
        var cover = new RenderTargetBitmap(96, 96, 96, 96, PixelFormats.Pbgra32); cover.Render(art);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(cover));
        var coverImage = new BitmapImage();
        using (var memory = new MemoryStream())
        {
            png.Save(memory); memory.Position = 0;
            coverImage.BeginInit(); coverImage.CacheOption = BitmapCacheOption.OnLoad; coverImage.StreamSource = memory; coverImage.EndInit();
        }
        var music = new NowPlayingWidget();
        void Play(int second)
        {
            typeof(NowPlayingWidget).GetMethod("Render", Private, new[] { typeof(MediaSnapshot) })!.Invoke(music, new object[]
            {
                new MediaSnapshot("Afterglow", "Mira Vale", "Spotify", false, TimeSpan.FromSeconds(second), TimeSpan.FromSeconds(190),
                    DateTimeOffset.Now, coverImage, "Spotify", TimeSpan.Zero, true),
            });
            ((WaveBar)music.FindName("Progress")).Value = second * 100.0 / 190;
        }
        Play(74);

        var todo = new TodoWidget();
        todo.Config.Settings["items"] = en
            ? """[{"Text":"Draft the proposal","Done":false},{"Text":"Review the visuals","Done":false},{"Text":"Tidy the workspace","Done":false}]"""
            : """[{"Text":"İlk taslağı hazırla","Done":false},{"Text":"Görselleri gözden geçir","Done":false},{"Text":"Çalışma alanını düzenle","Done":false}]""";
        todo.OnStart();
        var note = new NoteWidget();
        note.Config.Settings["text"] = T("Bugünkü odak\n\n• Proje taslağını hazırla\n• Kısa bir mola ver", "Today's focus\n\n• Draft the project\n• Take a short break");
        note.OnStart();

        // ---- Dock: pencere hiç açılmaz, böylece çalışan uygulamalar taranmaz. ----
        var dock = new DockWindow(manager);
        var dockRoot = (FrameworkElement)dock.Content;
        dock.Content = null;
        Call(dock, "ApplyEntries");

        // ---- Sahne ----
        var scene = new Canvas { Width = 1600, Height = 900, ClipToBounds = true };
        scene.Background = new LinearGradientBrush(Color.FromRgb(0x0C, 0x10, 0x16), Color.FromRgb(0x10, 0x22, 0x1C), new Point(0, 0), new Point(1, 1));
        scene.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, new FontFamily("Segoe UI Variable Text, Segoe UI"));
        void Put(UIElement element, double x, double y) { Canvas.SetLeft(element, x); Canvas.SetTop(element, y); scene.Children.Add(element); }
        Brush Paint(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        TextBlock Label(string text, double size, string color, FontWeight? weight = null) =>
            new() { Text = text, FontSize = size, Foreground = Paint(color), FontWeight = weight ?? FontWeights.Normal };

        var barView = new Image { Source = normalBar, Width = 1600 };
        Put(barView, 0, 0);
        var ringView = new Image { Source = ring, Width = ring?.PixelWidth ?? 0, Visibility = Visibility.Collapsed };
        Put(ringView, 800 - (ring?.PixelWidth ?? 0) / 2.0, 4);
        var version = typeof(DockWindow).Assembly.GetName().Version!.ToString(3);
        Put(new Rectangle { Width = 6, Height = 24, Fill = Paint("#1DB954") }, 96, 152);
        Put(Label("DESKWIDGETS " + version, 17, "#A9B0BD", FontWeights.SemiBold), 114, 152);
        Put(Label(T("Masaüstün.", "Your desktop."), 54, "#F4F6FA", FontWeights.SemiBold), 92, 196);
        Put(Label(T("Senin düzenin.", "Your way."), 54, "#1DB954", FontWeights.SemiBold), 92, 262);
        Put(Label(T("Dock, üst çubuk ve widget'lar.\nTek uygulama. Yalnızca ihtiyacın olan.", "A Dock, a top bar and widgets.\nOne app. Only what you need."), 21, "#C3C9D4"), 96, 356);
        var step = Label("", 16, "#1DB954", FontWeights.SemiBold); Put(step, 96, 590);
        var caption = Label("", 19, "#E3E7EE"); Put(caption, 96, 628);
        var marks = Enumerable.Range(0, 4).Select(i => { var mark = new Rectangle { Width = 38, Height = 3 }; Put(mark, 96 + i * 50, 678); return mark; }).ToArray();
        Put(Label(T("ÖRNEK ÇALIŞMA ALANI · GERÇEK ARAYÜZ BİLEŞENLERİ", "SAMPLE WORKSPACE · REAL INTERFACE COMPONENTS"), 12, "#7C8494"), 96, 704);

        FrameworkElement[] left = { clock, system, note }, right = { weather, music, todo };
        foreach (var widget in left.Concat(right)) scene.Children.Add(widget);
        var dockHost = new Grid { Width = 900, Height = 170 };
        dockHost.Children.Add(dockRoot);
        Put(dockHost, 350, 726);
        var pointer = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M0,0 L0,21 L5,16 L9,24 L13,22 L9,15 L16,15 Z"), Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1.2,
        };
        Put(pointer, 640, 520);

        var window = new Window { Content = scene, SizeToContent = SizeToContent.WidthAndHeight, WindowStyle = WindowStyle.None, ShowActivated = false, Left = -4000, Top = 0 };
        window.SetResourceReference(Window.ForegroundProperty, "TextPrimary");
        window.Show(); Pump(2500);

        void Stack(FrameworkElement[] column, double x)
        {
            double y = 72;
            foreach (var widget in column)
            {
                Canvas.SetLeft(widget, x); Canvas.SetTop(widget, y);
                y += widget.ActualHeight + 14;
            }
            Console.WriteLine($"column {x}: bottom {y:0}, width {column.Max(w => w.ActualWidth):0}");
        }
        Stack(left, 800);
        Stack(right, 1150);
        Pump(100);

        var strip = (FrameworkElement)Field(dock, "_icons");
        var checkbox = Descendants(todo).OfType<CheckBox>().First();
        Directory.CreateDirectory(output);
        bool ticked = false;
        var steps = new[] { T("HEPSİ BİR ARADA", "ALL TOGETHER"), "DOCK", T("WIDGET'LAR", "WIDGETS"), T("ODAK MODU", "FOCUS MODE") };
        var captions = new[]
        {
            T("Çalışma alanın tek bakışta.", "See the whole workspace at a glance."),
            T("Simgelerin üzerinde gezin, büyüsün.", "Move across icons to magnify them."),
            T("Görevi işaretle. Günün gözünün önünde.", "Tick off a task. Keep your day in view."),
            T("Ctrl+Alt+F: Dock gizlenir, 25 dakika başlar.", "Ctrl+Alt+F: the Dock hides, 25 minutes start."),
        };
        static double Ease(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
        Point Move(Point from, Point to, double t) => from + (to - from) * Ease(t);

        for (int frame = 0; frame < 4 * Act; frame++)
        {
            int act = frame / Act;
            double t = (frame % Act) / (double)Act;
            step.Text = $"0{act + 1} / {steps[act]}";
            caption.Text = captions[act];
            for (int i = 0; i < marks.Length; i++) marks[i].Fill = Paint(i == act ? "#1DB954" : "#33FFFFFF");
            if (frame % Fps == 0) Play(74 + frame / Fps);

            var origin = strip.TranslatePoint(new Point(), scene);
            double middle = origin.Y + strip.ActualHeight / 2;
            var dockStart = new Point(origin.X + 10, middle);
            var dockEnd = new Point(origin.X + strip.ActualWidth - 10, middle);
            var box = checkbox.TranslatePoint(new Point(checkbox.ActualWidth / 2, checkbox.ActualHeight / 2), scene);
            var rest = new Point(640, 520);
            Point at = act switch
            {
                0 => rest,
                1 => t < .25 ? Move(rest, dockStart, t / .25) : t < .9 ? Move(dockStart, dockEnd, (t - .25) / .65) : dockEnd,
                2 => t < .4 ? Move(dockEnd, box, t / .4) : t < .65 ? box : Move(box, rest, (t - .65) / .35),
                _ => rest,
            };
            Canvas.SetLeft(pointer, at.X); Canvas.SetTop(pointer, at.Y);

            Call(dock, "Zoom", act == 1 && t >= .22 && t < .92 ? at.X - origin.X : (double?)null);
            if (act == 2 && t >= .45 && !ticked)
            {
                ticked = true;
                checkbox.IsChecked = true;
                checkbox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Pump(80);
            }

            bool focus = act == 3 && t >= .15;
            barView.Source = focus ? focusBar : normalBar;
            ringView.Visibility = focus ? Visibility.Visible : Visibility.Collapsed;
            // Döngü başa dönerken Dock yumuşakça geri gelsin.
            double hidden = act != 3 ? 0 : t < .8 ? Ease((t - .15) / .2) : 1 - Ease((t - .8) / .2);
            Canvas.SetTop(dockHost, 726 + 190 * hidden);

            Pump(15);
            Save(Snapshot(scene, 1600, 900), IOPath.Combine(output, $"f{frame:000}.png"));
        }

        // ---- Kapak (yalnızca İngilizce, 2:1): aynı bileşenler, daha sıkı yerleşim. ----
        if (en)
        {
            foreach (var item in new UIElement[] { step, caption, pointer, ringView, note, todo }.Concat(marks)) item.Visibility = Visibility.Collapsed;
            barView.Source = normalBar;
            scene.Height = 800;
            Canvas.SetTop(dockHost, 626);
            FrameworkElement[] first = { clock, system }, second = { weather, music };
            Stack(first, 800);
            Stack(second, 1160);
            Call(dock, "Zoom", (double?)null);
            Pump(300);
            var coverShot = new RenderTargetBitmap(1774, 887, 96 * 1774 / 1600.0, 96 * 887 / 800.0, PixelFormats.Pbgra32);
            coverShot.Render(scene);
            Save(coverShot, IOPath.Combine(output, "cover.png"));
        }
        window.Close();

        // ---- Takvim paneli ----
        var clipboard = new ClipboardHistoryService(() => false);
        Console.WriteLine("calendar");
        typeof(IslandWindow).GetField("_manager", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, manager);
        var island = (Window)typeof(IslandWindow).GetConstructors(Private)[0]
            .Invoke(new object[] { manager, assistant, clipboard, IntPtr.Zero, "calendar", false });
        Console.WriteLine("calendar built");
        island.Show(); Pump(900);
        Console.WriteLine("calendar shown");
        var card = (FrameworkElement)Field(island, "_root");
        SaveOn(card, IOPath.Combine(output, "calendar.png"));
        island.Close();

        Console.WriteLine("command box");
        // ---- Komut kutusu: favoriler → hesap → kişisel komut ----
        var folder = new CommandLink(T("Proje klasörü", "Project folder"), @"C:\Demo\Proje");
        var editorApp = new CommandLink(T("Not Defteri", "Notepad"), "Example.Notepad!App");
        var group = new PersonalCommand { Name = T("çalışma alanı", "workspace"), Targets = { folder, editorApp } };
        settings.PersonalCommands.Add(group);
        settings.CommandFavorites.Add(new CommandReference("personal", group.Id, group.Name));
        var engine = new CommandEngine(manager, assistant, () => { }, _ => { }, _ => { });
        var palette = new CommandWindow(engine, false, Array.Empty<InstalledApp>());
        var paletteView = (FrameworkElement)palette.Content;
        palette.Content = null;
        typeof(CommandWindow).GetField("_apps", Private)!.SetValue(palette, new[] { new InstalledApp(editorApp.Name, editorApp.Target) });

        var stage = new Canvas { Width = 960, Height = 548, Background = scene.Background.Clone(), ClipToBounds = true };
        stage.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, new FontFamily("Segoe UI Variable Text, Segoe UI"));
        void Add(UIElement element, double x, double y) { Canvas.SetLeft(element, x); Canvas.SetTop(element, y); stage.Children.Add(element); }
        Add(new Rectangle { Width = 5, Height = 20, Fill = Paint("#1DB954") }, 40, 62);
        Add(Label("Ctrl+Alt+K", 15, "#A9B0BD", FontWeights.SemiBold), 56, 62);
        Add(Label(T("Yaz.\nBul.\nAç.", "Type.\nFind.\nOpen."), 40, "#F4F6FA", FontWeights.SemiBold), 38, 104);
        var hint = Label("", 15, "#1DB954", FontWeights.SemiBold); Add(hint, 40, 300);
        Add(Label(T("ÖRNEK VERİ · GERÇEK ARAYÜZ", "SAMPLE DATA · REAL INTERFACE"), 11, "#7C8494"), 40, 500);
        paletteView.Width = 600; paletteView.Height = 500;
        Add(paletteView, 320, 24);
        var host = new Window { Content = stage, SizeToContent = SizeToContent.WidthAndHeight, WindowStyle = WindowStyle.None, ShowActivated = false, Left = -4000, Top = 0 };
        host.SetResourceReference(Window.ForegroundProperty, "TextPrimary");
        host.Show(); Pump(800);
        // Boş sorguda liste yalnızca metin değişince dolar.
        palette.SetQuery("x"); palette.SetQuery(""); Pump(200);

        string last = "";
        for (int frame = 0; frame < 120; frame++)
        {
            // 0-4 sn favoriler, 4-7 sn hesap, 7-12 sn kişisel komut; yazı harf harf gelir.
            string full = frame < 40 ? "" : frame < 75 ? "250*18%" : T("çalışma alanı", "workspace");
            int since = frame < 40 ? 0 : frame < 75 ? frame - 40 : frame - 75;
            string typed = full[..Math.Min(full.Length, since / 2 + (full.Length > 0 ? 1 : 0))];
            hint.Text = frame < 40 ? T("Favorilerin hazır.", "Your favorites, ready.")
                : frame < 75 ? T("Hesap yap.", "Calculate.") : T("Birlikte aç.", "Open together.");
            if (typed != last)
            {
                palette.SetQuery(last = typed);
                Pump(60);
            }
            Save(Snapshot(stage, 960, 548), IOPath.Combine(output, $"c{frame:000}.png"));
        }
        palette.SetQuery(""); Pump(100);
        SaveOn(paletteView, IOPath.Combine(output, "command-palette.png"));
        host.Close();
    }

    /// <summary>Kartı, cam yüzeyi okunur kalsın diye koyu zemin üstünde kaydeder.</summary>
    private static void SaveOn(FrameworkElement element, string path)
    {
        element.UpdateLayout();
        double width = element.ActualWidth + 40, height = element.ActualHeight + 40;
        var drawing = new DrawingVisual();
        using (var dc = drawing.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x0E, 0x16, 0x19)), null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.None }, null, new Rect(20, 20, element.ActualWidth, element.ActualHeight));
        }
        var image = new RenderTargetBitmap((int)(width * 1.25), (int)(height * 1.25), 120, 120, PixelFormats.Pbgra32);
        image.Render(drawing);
        Save(image, path);
    }

    private static BitmapSource Snapshot(FrameworkElement element, double width, double height)
    {
        element.UpdateLayout();
        var image = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        image.Render(element);
        return image;
    }

    private static void Save(BitmapSource image, string path)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(path);
        png.Save(file);
    }

    private static object Field(object target, string name) => target.GetType().GetField(name, Private)!.GetValue(target)!;

    private static void Call(object target, string name, params object?[] arguments) =>
        target.GetType().GetMethods(Private).Single(m => m.Name == name && m.GetParameters().Length == arguments.Length).Invoke(target, arguments);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}

using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;

/// <summary>Başlat panelini ve denetim merkezini örnek ayarlarla çizer; kullanıcı ayarlarına yazmaz.</summary>
internal static class StartDesignTests
{
    internal static void Run(string output)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { Draw(output); } catch (Exception ex) { failure = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Exception("Başlat çizimi", failure);
    }

    private static void Draw(string output)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var settings = new AppSettings
        {
            FirstRunDone = true, TourDone = true, ThemeStyle = "crystal-obsidian",
            StartPins = new[] { "notepad.exe", "explorer.exe", "System32\\calc.exe", "System32\\mspaint.exe", "System32\\cmd.exe" }
                .Select(p => new DockItem(Path.GetFileNameWithoutExtension(p), Path.Combine(windows, p))).ToList(),
        };
        ThemeService.Apply(settings);
        var manager = new WidgetManager(settings);
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
        typeof(StartPanel).GetField("_manager", hidden)!.SetValue(null, manager);
        var panel = (StartPanel)Activator.CreateInstance(typeof(StartPanel), true)!;
        // Panel odağı kaybedince kendini kapatmasın.
        typeof(StartPanel).GetField("_picking", hidden)!.SetValue(panel, true);
        // Uygulama listesi panelin kendi açılış yolu olmadan verilir; ikonlar görünür oldukça yüklenir.
        var index = AppIndex.GetAsync();
        while (!index.IsCompleted) Pump();
        typeof(StartPanel).GetField("_apps", hidden)!.SetValue(panel, index.Result);
        void Show(string name, string? category, int view)
        {
            settings.StartLook.AllView = view;
            typeof(StartPanel).GetField("_category", hidden)!.SetValue(panel, category);
            typeof(StartPanel).GetMethod("Render", hidden, Type.EmptyTypes)!.Invoke(panel, null);
            Save(panel, Path.Combine(output, name), 2500);
        }
        Show("start.png", null, 0);
        var scroll = Find(panel);
        scroll?.ScrollToVerticalOffset(190);
        Save(panel, Path.Combine(output, "start-scrolled.png"), 2500);
        Show("start-category.png", "Sistem ve araçlar", 0);
        Show("start-list.png", null, 1);
        // Özelleştirme sayfasında hiçbir yazı kesilmemeli ve taşmamalı (her panel boyutu, iki dil).
        var clipped = new List<string>();
        foreach (var language in new[] { "tr", "en" })
        foreach (var size in new[] { 0, 1, 2 })
        {
            DeskWidgets.Core.Localization.Use(language);
            settings.StartLook.Size = size;
            typeof(StartPanel).GetMethod("ApplyLook", hidden)!.Invoke(panel, null);
            typeof(StartPanel).GetField("_customizing", hidden)!.SetValue(panel, true);
            Show($"start-customize-{language}-{size}.png", null, 0);
            foreach (var text in Texts(panel).Where(t => t.IsVisible && t.Text.Length > 0))
                if (System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(text) is { } clip
                    && (clip.Bounds.Height < text.RenderSize.Height - .5 || clip.Bounds.Width < text.RenderSize.Width - .5))
                    clipped.Add($"{language}/{size}: {text.Text}");
        }
        DeskWidgets.Core.Localization.Use("tr");
        Console.WriteLine(clipped.Count == 0 ? "PASS: Başlat özelleştirmede kesilen yazı yok" : "KALDI: " + string.Join(" | ", clipped.Distinct()));
        foreach (var group in AppCategories.Group(index.Result))
            Console.WriteLine($"{group.Name}: {string.Join(", ", group.Apps.Select(a => a.Name))}");

        using var assistant = new AssistantService(manager);
        var center = new Window
        {
            Content = ControlCenter.Build(manager, assistant, () => { }, () => { }), SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None, ShowActivated = false, Background = new SolidColorBrush(Color.FromRgb(0x17, 0x1E, 0x2B)),
            Foreground = Brushes.White,
        };
        Save(center, Path.Combine(output, "center.png"), 2500);
        app.Shutdown();
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static IEnumerable<System.Windows.Controls.TextBlock> Texts(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is System.Windows.Controls.TextBlock text) yield return text;
            foreach (var nested in Texts(child)) yield return nested;
        }
    }

    private static System.Windows.Controls.ScrollViewer? Find(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is System.Windows.Controls.ScrollViewer { ScrollableHeight: > 100 } viewer) return viewer;
            if (Find(child) is { } found) return found;
        }
        return null;
    }

    private static void Save(Window window, string path, int wait)
    {
        window.Show();
        window.Left = -4000;
        var until = Environment.TickCount64 + wait;
        while (Environment.TickCount64 < until)
        {
            var frame = new DispatcherFrame();
            window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            Thread.Sleep(20);
        }
        var content = (FrameworkElement)window.Content;
        var image = new RenderTargetBitmap((int)(content.ActualWidth * 1.25), (int)(content.ActualHeight * 1.25), 120, 120, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (var dc = backdrop.RenderOpen()) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x4A, 0x5A, 0x78)), null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
        image.Render(backdrop);
        image.Render(content);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(path);
        png.Save(file);
        // Panel birkaç kez çizildiği için açık kalır; testin sonunda uygulamayla birlikte kapanır.
        if (window is not StartPanel) window.Close();
    }
}

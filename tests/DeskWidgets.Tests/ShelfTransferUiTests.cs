using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;

internal static class ShelfTransferUiTests
{
    public static void Run(string? snapshot)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try { CheckWindows(snapshot); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    private static void CheckWindows(string? snapshot)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var resource in new[] { "Styles", "Panel", "Menu" })
            application.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{resource}.xaml")
            });
        string root = Path.Combine(Path.GetTempPath(), "dw-shelf-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var windows = new List<Window>();
        try
        {
            string source = Path.Combine(root, "sample.txt");
            File.WriteAllText(source, "Örnek dosya");
            string destination = Path.Combine(root, "destination");
            Directory.CreateDirectory(destination);
            var settings = new AppSettings { Shelf = new() { source } };
            ThemeService.Apply(settings);
            int saves = 0;
            Window MakeView()
            {
                var view = new ShelfView(settings, () => saves++, showClose: true);
                var window = new Window { Content = new Border { Style = (Style)application.FindResource("WidgetCard"), Child = view },
                    SizeToContent = SizeToContent.WidthAndHeight, Title = "Raf aktarım testi" };
                window.SetResourceReference(Window.ForegroundProperty, "TextPrimary");
                window.SetResourceReference(Window.BackgroundProperty, "PopupBackground");
                windows.Add(window);
                window.Show();
                return window;
            }
            var first = MakeView();
            var second = MakeView();
            var session = ShelfTransferSession.For(settings);
            var task = session.StartAsync(settings, () => saves++, destination, move: false);
            Check(session.Busy && !Find(first, "Kopyala…").IsEnabled && !Find(second, "Taşı…").IsEnabled,
                "İki görünüm de aktarım boyunca çakışan işlemleri engellemeli.");
            Check(Find(first, "İptal").IsEnabled && Find(second, "İptal").IsEnabled, "İptal iki görünümde de kullanılabilmeli.");
            var rejected = session.StartAsync(settings, () => saves++, destination, move: false);
            Check(rejected.IsCompletedSuccessfully && !rejected.Result, "Aynı raf ikinci aktarımı başlatmamalı.");
            if (snapshot is not null) Snapshot(second, snapshot);
            first.Close();
            Check(session.Busy, "Raf penceresini kapatmak aktarımı iptal etmemeli.");
            var reopened = MakeView();
            Check(ReferenceEquals(session, ShelfTransferSession.For(settings)), "Yeniden açılan görünüm ortak aktarımı kullanmalı.");
            Click(Find(second, "İptal"));
            Check(!Find(second, "İptal").IsEnabled, "İptal istendikten sonra düğme tekrar çalışmamalı.");
            PumpUntil(task);
            Check(!session.Busy && File.Exists(source) && Find(reopened, "Kopyala…").IsEnabled,
                "İptal sonrası kaynak korunmalı ve düğmeler yeniden açılmalı.");

            task = session.StartAsync(settings, () => saves++, destination, move: true);
            PumpUntil(task);
            Check(!session.Busy && !File.Exists(source) && settings.Shelf.Count == 0 && saves == 1,
                "Başarılı taşımadan sonra raf yolları bir kez kaydedilmeli.");
            Check(Directory.GetFiles(destination).All(file => !file.EndsWith(".partial")), "Yarım dosya kalmamalı.");

            string lockedPath = Path.Combine(root, "locked.txt");
            File.WriteAllText(lockedPath, "Kilitli örnek");
            settings.Shelf.Add(lockedPath);
            using (var locked = new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                task = session.StartAsync(settings, () => saves++, destination, move: false);
                PumpUntil(task);
            }
            Check(session.Errors.Count == 1 && Find(second, "Ayrıntılar").Visibility == Visibility.Visible,
                "Aktarım hataları görünür ayrıntılara bağlanmalı.");
            Check(!session.Busy && settings.Shelf.Contains(lockedPath), "Hata alan kaynak rafta kalmalı.");
            var closingTransfer = session.StartAsync(settings, () => saves++, destination, move: false);
            var closing = ShelfTransferSession.CancelAllAsync();
            PumpUntil(closing);
            Check(closingTransfer.IsCompleted && !session.Busy && File.Exists(lockedPath),
                "Uygulama kapanışı süren aktarımların temizlenmesini beklemeli.");
            Console.WriteLine("GEÇTİ  Raf WPF: ortak ilerleme, iptal, yeniden açma, eşzamanlılık, taşıma ve hata ayrıntıları.");
        }
        finally
        {
            foreach (var window in windows) window.Close();
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Snapshot(Window window, string path)
    {
        window.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(window);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static void PumpUntil(Task task)
    {
        var frame = new DispatcherFrame();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) =>
        {
            if (!task.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(20)) return;
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
        Check(task.IsCompleted, "Raf testi zaman aşımına uğradı.");
        task.GetAwaiter().GetResult();
    }

    private static Button Find(DependencyObject root, string text) => Walk(root).OfType<Button>().First(button =>
        button.Content is StackPanel panel && panel.Children.OfType<TextBlock>().Any(label => label.Text == text));
    private static IEnumerable<DependencyObject> Walk(DependencyObject element)
    {
        yield return element;
        foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
            foreach (var next in Walk(child)) yield return next;
    }
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

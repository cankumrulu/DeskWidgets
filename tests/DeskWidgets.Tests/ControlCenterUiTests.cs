using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;

/// <summary>Denetim merkezini örnek ayarlarla çizer; sıralama, gizleme ve kayıt davranışını dener.</summary>
internal static class ControlCenterUiTests
{
    public static void Run(string? output)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { Test(output); }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Exception("Control center", failure);
    }

    private static void Test(string? output)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        var settings = new AppSettings { FirstRunDone = true, TourDone = true, DockItems = [] };
        ThemeService.Apply(settings);
        var manager = new WidgetManager(settings, _ => { });
        using var assistant = new AssistantService(manager);

        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
            Console.WriteLine("PASS: " + name);
        }

        Check(ControlCenter.Arrange(["a", "b", "c"], ["c", "x", "a"]).SequenceEqual(["c", "a", "b"]),
            "kayıtlı sıra korunur, yeni düğme kaybolmaz");

        var panel = (StackPanel)ControlCenter.Build(manager, assistant, () => { }, () => { });
        var window = new Window
        {
            Content = new Border { Child = panel, Padding = new Thickness(10) }, SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None, ShowActivated = false, Background = ThemeService.Tone("#FF192130"),
        };
        window.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        window.Show();
        void Wait(int ms)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
        void Shot(string file)
        {
            if (output == null) return;
            System.IO.Directory.CreateDirectory(output);
            var root = (FrameworkElement)window.Content;
            var image = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * 1.5), (int)Math.Ceiling(root.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                var area = new Rect(0, 0, root.ActualWidth, root.ActualHeight);
                context.DrawRectangle(window.Background, null, area);
                context.DrawRectangle(new VisualBrush(root), null, area);
            }
            image.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = System.IO.File.Create(System.IO.Path.Combine(output, file));
            encoder.Save(stream);
        }
        Wait(2500);
        Shot("control.png");

        var grid = panel.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().First(g => g.Children.Count > 8);
        var board = new ControlCenter.TileBoard(settings, () => { });
        foreach (var id in new[] { "one", "two", "three" }) board.Add(id, new Button());
        board.Show();
        board.Move("three", "one");
        Check(settings.ControlOrder.SequenceEqual(["three", "one", "two"]), "taşıma sırayı kaydeder");
        board.Toggle("one");
        Check(((Button)board.Grid.Children[1]).Visibility == Visibility.Collapsed, "gizlenen kutu görünmez");
        board.SetEditing(true);
        Check(((Button)board.Grid.Children[1]).Visibility == Visibility.Visible, "düzenlemede gizlenen geri getirilebilir");
        board.Reset();
        Check(settings.ControlOrder.Count == 0 && settings.HiddenControls.Count == 0, "varsayılana dönülür");
        Check(grid.Columns == 4 && grid.Children.Count >= 12, "dört sütunlu kutular");

        var edit = panel.Children.OfType<DockPanel>().First().Children.OfType<Button>().First();
        edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Wait(1200);
        Shot("control-edit.png");

        window.Close();
        app.Shutdown();
    }
}

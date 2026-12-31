using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;

internal static class GalleryTests
{
    internal static void Run()
    {
        var thread = new Thread(Check);
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }

    static void Check()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" })
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        var settings = new AppSettings { AutoSettingsBackup = false };
        ThemeService.Apply(settings);
        var library = Wallpaper.EngineLibrary() ?? throw new Exception("Steam missing");
        settings.Wallpapers.AddRange(library.Usable);
        var manager = new WidgetManager(settings, _ => throw new Exception("unexpected save"));
        WallpaperWindow.Open(manager);
        var window = app.Windows.OfType<WallpaperWindow>().Single();
        T Field<T>(string name) => (T)typeof(WallpaperWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        var gallery = Field<WrapPanel>("_gallery");
        var filters = Field<WrapPanel>("_filters");
        var frame = new DispatcherFrame();
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        if(filters.Children.OfType<Button>().Count()!=5) throw new Exception("Unexpected filter");
        if(gallery.Children.OfType<Button>().Any(b=>b.ContextMenu.Items.Count!=1)) throw new Exception("Unexpected menu");
        Console.WriteLine($"Available {gallery.Children.Count}, skipped {library.Skipped}");
        for (int i = 1; i <= 4; i++)
        {
            var button = (Button)filters.Children[i];
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Console.WriteLine($"{button.Content} {gallery.Children.OfType<Button>().Count()}");
        }
        var batch=new WallpaperImportWindow(window,manager);
        batch.Show();
        var deadline=DateTime.UtcNow.AddSeconds(10);
        var list=(StackPanel)typeof(WallpaperImportWindow).GetField("_list",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(batch)!;
        while(list.Children.Count==0 && DateTime.UtcNow<deadline)
        {
            var iteration=new DispatcherFrame();
            var delay=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(100)};
            delay.Tick+=(_,_)=>{delay.Stop();iteration.Continue=false;};
            delay.Start();
            Dispatcher.PushFrame(iteration);
        }
        var buttons=((StackPanel)((DockPanel)((Border)batch.Content).Child).Children[0]).Children.OfType<WrapPanel>().Single().Children.OfType<Button>().ToArray();
        buttons[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        int scenes=list.Children.OfType<CheckBox>().Count(c=>c.IsChecked==true);
        if(scenes==0 && EngineRecorder.Supported) throw new Exception("No scenes");
        Console.WriteLine($"Batch picker: {list.Children.Count} items, {scenes} scenes");
        batch.UpdateLayout();
        var visual=(FrameworkElement)batch.Content;
        var shot=new System.Windows.Media.Imaging.RenderTargetBitmap((int)visual.ActualWidth,(int)visual.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        shot.Render(visual);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
        png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(shot));
        using (var file=File.Create("publish/wallpaper-batch.png")) png.Save(file);
        buttons[3].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(list.Children.OfType<CheckBox>().Any(c=>c.IsChecked==true)) throw new Exception("Clear failed");
        batch.Close();
        window.Close();
        app.Shutdown();
    }
}

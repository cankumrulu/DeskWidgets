using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DeskWidgets.Core;

internal static class PeripheralWindowTest
{
    public static void Run()
    {
        Exception? failure=null;
        var thread=new Thread(()=>{
            try { Test(); } catch(Exception e) { failure=e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
        if (failure!=null) throw failure;
    }

    private static void Test()
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[]{"Styles","Panel","Menu"})
            app.Resources.MergedDictionaries.Add(new ResourceDictionary {Source=new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml")});
        var settings=new AppSettings {FirstRunDone=true,TourDone=true,DockItems=[]};
        ThemeService.Apply(settings);
        var manager=new WidgetManager(settings,_=>{});
        if (Environment.GetCommandLineArgs().Contains("--overview"))
        {
            var overview=ControlCenter.BatteryOverview(manager,new(),()=>{});
            bool narrow=Environment.GetCommandLineArgs().Contains("--narrow");
            if (narrow)
            {
                var sample=new DeskWidgets.Tools.DeviceBattery.Device("Test",100);
                var make=typeof(ControlCenter).GetMethod("BatteryCard",BindingFlags.Static|BindingFlags.NonPublic)!;
                settings.PeripheralNames[sample.Key]="Uzun cihaz adı • Wireless Gaming Headset HyperSpeed";
                var tile=(Border)make.Invoke(null,[sample,settings,new RingGauge(),""])!;
                tile.Measure(new Size(212,double.PositiveInfinity));
                tile.Arrange(new Rect(0,0,212,tile.DesiredSize.Height));
                var row=(DockPanel)tile.Child;
                var label=(TextBlock)row.Children[1];
                if (label.ActualWidth+label.Margin.Left+label.Margin.Right+0.5<label.DesiredSize.Width || row.Children[2].DesiredSize.Height<30)
                    throw new Exception("Battery label clipped or name not wrapped");
                Console.WriteLine("PASS: narrow battery layout");
            }
            overview.Margin=new Thickness(12);
            var window=new Window { Content=overview, Width=344,
                SizeToContent=SizeToContent.Height, WindowStyle=WindowStyle.None,
                Background=ThemeService.Tone("#FF192130"), ShowActivated=false };
            window.SetResourceReference(Window.ForegroundProperty,"TextPrimary");
            var wait=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(200) };
            int ticks=0;
            bool ready=false;
            wait.Tick+=(_,_)=>{
                var devices=(Panel)overview.Children[overview.Children.Count-1];
                if (devices.Children.Count>0 && devices.ActualHeight>0)
                {
                    if (Environment.GetEnvironmentVariable("DW_BATTERY_PREVIEW") is string target)
                    {
                        var image=new System.Windows.Media.Imaging.RenderTargetBitmap(688,
                            (int)Math.Ceiling(window.ActualHeight*2),192,192,System.Windows.Media.PixelFormats.Pbgra32);
                        image.Render(window);
                        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
                        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                        using var file=System.IO.File.Create(target);
                        encoder.Save(file);
                    }
                    ready=true;
                    Console.WriteLine("Battery overview rows: "+devices.Children.Count);
                    wait.Stop();
                    window.Close();
                }
                else if (++ticks>75) window.Close();
            };
            wait.Start();
            window.ShowDialog();
            wait.Stop();
            app.Shutdown();
            if (!ready) throw new Exception("Battery overview did not load");
            return;
        }
        var panel=new PanelWindow(manager);
        panel.Show();
        panel.SelectTab("Genel");
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(200)};
        int attempts=0;
        bool report=false;
        bool passed=false;
        timer.Tick+=(_,_)=>{
            if (panel.OwnedWindows.Count<1) return;
            var modal=panel.OwnedWindows[0];
            if (++attempts>70) { modal.Close(); return; }
            var stack=(StackPanel)((ScrollViewer)modal.Content).Content;
            var status=(TextBlock)stack.Children[1];
            if (status.Text==DeskWidgets.Core.Localization.T("Taranıyor…")) return;
            if (!report)
            {
                report=true;
                ((Button)((WrapPanel)stack.Children[0]).Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                return;
            }
            var text=((TextBox)stack.Children[3]).Text;
            if (text.Length==0) return;
            passed=!text.Contains('#') && !text.Contains((char)92);
            Console.WriteLine("Rows: "+((StackPanel)stack.Children[2]).Children.Count);
            modal.Close();
        };
        timer.Start();
        typeof(PanelWindow).GetMethod("OpenBatteries",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(panel,null);
        timer.Stop(); panel.Close(); app.Shutdown();
        if (!passed) throw new Exception("Battery settings or diagnostics failed");
        Console.WriteLine("PASS: battery window and redacted diagnostics");
    }
}

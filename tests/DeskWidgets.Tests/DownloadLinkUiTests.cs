using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;
using L = DeskWidgets.Core.Localization;

internal static class DownloadLinkUiTests
{
    internal static void Run(string language)
    {
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() => { try { Check(language); } catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); error?.Throw();
    }
    private static void Check(string language)
    {
        L.Use(language);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        var settings = new AppSettings { FirstRunDone = true, TourDone = true, AutoSettingsBackup = false };
        ThemeService.Apply(settings);
        var manager = new WidgetManager(settings, _ => throw new Exception("UI link validation must not save user settings."));
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        DownloadWindow.Open(manager, "https://www.youtube.com/shorts/test_clip?feature=share&t=3");
        var window = app.Windows.OfType<DownloadWindow>().Single();
        try
        {
            var input = (TextBox)typeof(DownloadWindow).GetField("_url", flags)!.GetValue(window)!;
            if (input.Text != "https://www.youtube.com/shorts/test_clip?feature=share&t=3") throw new Exception("Complete URL was not displayed.");
            Console.WriteLine("PASS: " + language + ": complete URL including query is displayed");
            int jobs = Downloader.Jobs.Count;
            input.Text = "https://www.youtube.com/";
            var button = (Button)typeof(DownloadWindow).GetField("_start", flags)!.GetValue(window)!;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame);
            var note = (TextBlock)typeof(DownloadWindow).GetField("_note", flags)!.GetValue(window)!;
            if (Downloader.Jobs.Count != jobs || note.Text != L.T("Tam video bağlantısı gerekli. Ana sayfa yerine videonun kendi bağlantısını kullan.")) throw new Exception("Homepage was not blocked before download.");
            Console.WriteLine("PASS: " + language + ": homepage blocked with translated explanation, no download or install started");
            var failed = new DownloadJob { Url = "https://cdn.example/video.m3u8?token=expired", Format = DownloadFormat.P1080, Folder = Path.GetTempPath(), Failed = true, Finished = true };
            typeof(DownloadWindow).GetMethod("AddRow", flags)!.Invoke(window, new object[] { failed, false });
            var rows = (StackPanel)typeof(DownloadWindow).GetField("_jobs", flags)!.GetValue(window)!;
            var edit = ((DockPanel)rows.Children[rows.Children.Count - 1]).Children.OfType<Button>().Single();
            if (!Equals(edit.Content, L.T("Bağlantıyı düzenle"))) throw new Exception("Failed job action is misleading.");
            edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (input.Text != failed.Url || note.Text != L.T("Bağlantıyı düzelt veya videodan yeniden kopyala, ardından İndir'e bas.")) throw new Exception("Failed link editing did not preserve full URL and show recovery instruction.");
            failed.Cancel.Dispose();
            Console.WriteLine("PASS: " + language + ": failed link can be edited with full URL and translated recovery instructions");
        }
        finally { window.Close(); app.Shutdown(); }
    }
}

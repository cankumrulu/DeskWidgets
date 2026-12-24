using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;

internal static class TopBarOverflowUiTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run(string? output)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() => { try { CheckWindows(output); } catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); failure?.Throw();
    }
    private static void CheckWindows(string? output)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        var settings = new AppSettings { FirstRunDone = true, TourDone = true, HiddenBarItems = new() { "weather", "media" }, DockItems = new() };
        ThemeService.Apply(settings);
        var manager = new WidgetManager(settings); using var assistant = new AssistantService(manager);
        int opened = 0; var bar = new TopBarWindow(manager, assistant, () => opened++);
        void Check(bool ok, string text) { if (!ok) throw new Exception(text); Console.WriteLine("PASS: " + text); }
        try
        {
            bar.Show(); Pump(350);
            ((AppBar)typeof(TopBarWindow).GetField("_appBar", Private)!.GetValue(bar)!).Dispose();
            var timer = (DispatcherTimer)typeof(TopBarWindow).GetField("_timer", Private)!.GetValue(bar)!; timer.Stop();
            var now = DateTime.Now; var snapshot = new RateLimitSnapshot(new(42, now.AddHours(2)), new(19, now.AddDays(2)), now);
            typeof(UsageService).GetProperty("ClaudeAccountLimits")!.SetValue(null, snapshot);
            typeof(UsageService).GetProperty("CodexLimits")!.SetValue(null, snapshot);
            ((TextBlock)typeof(TopBarWindow).GetField("_app", Private)!.GetValue(bar)!).Text = "Örnek uygulama";
            ((TextBlock)typeof(TopBarWindow).GetField("_title", Private)!.GetValue(bar)!).Text = "Uzun pencere başlığı · örnek çalışma alanı";
            var items = (Dictionary<string, FrameworkElement>)typeof(TopBarWindow).GetField("_items", Private)!.GetValue(bar)!;
            void Layout(double width) { bar.Width = width; Pump(80); Call(bar, "UpdateResponsiveLayout"); bar.UpdateLayout(); }
            void Fits()
            {
                var rectangles = items.Values.Where(element => element.IsVisible && element.ActualWidth > 0).Select(element => element.TransformToAncestor(bar).TransformBounds(new Rect(element.RenderSize))).ToArray();
                Check(rectangles.All(rect => rect.Left >= -1 && rect.Right <= bar.ActualWidth + 1), $"WPF üst çubuk {bar.ActualWidth:0} genişlikte sınırlar içinde");
                bool overlap = false;
                for (int i = 0; i < rectangles.Length; i++) for (int j = i + 1; j < rectangles.Length; j++) { var intersection = Rect.Intersect(rectangles[i], rectangles[j]); if (!intersection.IsEmpty && intersection.Width > 1 && intersection.Height > 1) overlap = true; }
                Check(!overlap, $"WPF üst çubuk {bar.ActualWidth:0} genişlikte öğeler örtüşmez");
            }
            foreach (double width in new[] { 1400d, 900d, 640d, 400d, 260d }) { Layout(width); Fits(); }
            Check(bar.OverflowedItems.Contains("claude") && bar.OverflowedItems.Contains("codex"), "Çok dar çubukta Claude/Codex taşma menüsüne alınır");
            Check(!bar.OverflowedItems.Contains("weather") && !bar.OverflowedItems.Contains("media"), "Kullanıcının gizlediği öğeler taşma menüsüne sızmaz");
            Call(bar, "ShowOverflow"); Pump(80);
            Popup Popup() => (Popup)typeof(TopBarWindow).GetField("_openPopup", Private)!.GetValue(bar)!;
            var popup = Popup();
            var buttons = Descendants(popup.Child).OfType<Button>().ToArray();
            var command = buttons.Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Komut kutusu");
            command.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(opened == 1 && !popup.IsOpen, "Taşma menüsündeki komut kutusu düğmesi asıl eylemi çalıştırır");
            Call(bar, "ShowOverflow"); Pump(80); popup = Popup();
            Descendants(popup.Child).OfType<Button>().Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Claude Code kullanımı").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(80); var quota = Popup();
            Check(quota.IsOpen && Descendants(quota.Child).OfType<UsageDetailsView>().Any() && quota.PlacementTarget == bar.OnboardingElement("overflow"), "Claude ayrıntısı gizli öğe yerine görünür taşma düğmesine bağlanır");
            Check(Descendants(quota.Child).OfType<TextBlock>().Any(text => text.Text == "Bağlı · kullanım güncel"), "Kota kartı güncel bağlantı durumunu açıkça gösterir");
            quota.IsOpen = false;
            Call(bar, "ShowOverflow"); Pump(80);
            Descendants(Popup().Child).OfType<Button>().Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Codex kullanımı").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(80);
            Check(Popup().IsOpen && Descendants(Popup().Child).OfType<TextBlock>().Any(text => text.Text == "Codex kullanımı"), "Codex kartı da taşma menüsünden doğru sağlayıcıyla açılır");
            Popup().IsOpen = false;
            Layout(1400);
            Check(!bar.OverflowedItems.Contains("claude") && items["claude"].IsVisible, "Ekran genişleyince kota öğesi üst çubuğa geri döner");
            Check(settings.HiddenBarItems.SequenceEqual(new[] { "weather", "media" }), "Uyarlama kayıtlı görünürlük tercihlerini değiştirmez");
            if (output is not null)
            {
                Directory.CreateDirectory(output); Save(bar, Path.Combine(output, "topbar-wide.png"));
                Layout(640); Save(bar, Path.Combine(output, "topbar-narrow.png"));
                Call(bar, "ShowOverflow"); Pump(80); Save(Popup().Child, Path.Combine(output, "overflow-menu.png")); Popup().IsOpen = false;
                ThemeService.Apply(new AppSettings { CardColor = "#FFF7F7F7" }); Layout(640); Save(bar, Path.Combine(output, "topbar-light.png"));
            }
            bar.Close();
            Check(!timer.IsEnabled, "Üst çubuk kapanınca mevcut zamanlayıcı durur");
        }
        finally { if (bar.IsVisible) bar.Close(); app.Shutdown(); Dispatcher.CurrentDispatcher.InvokeShutdown(); }
    }
    private static void Call(TopBarWindow bar, string name) => typeof(TopBarWindow).GetMethod(name, Private)!.Invoke(bar, null);
    private static void Pump(int milliseconds) { var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) }; timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static void Save(UIElement element, string path) { element.UpdateLayout(); var size = element.RenderSize; var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32); bitmap.Render(element); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(path); encoder.Save(file); }
}

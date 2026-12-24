using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.ClipboardHistory;

internal static class ClipboardHistoryUiTests
{
    public static void Run(string? output)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            string root = Path.Combine(Path.GetTempPath(), "dw-clipboard-ui-" + Guid.NewGuid().ToString("N"));
            try { CheckWindows(root, output); } catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); failure?.Throw();
    }
    private static void CheckWindows(string root, string? output)
    {
        uint sequence = GetClipboardSequenceNumber();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var name in new[] { "Styles", "Panel", "Menu" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
        var settings = new AppSettings { FirstRunDone = true, TourDone = true }; ThemeService.Apply(settings);
        using var history = new ClipboardHistoryService(settings, root);
        var view = new ClipboardView(history, _ => { }, () => { });
        var window = new Window { Content = view, SizeToContent = SizeToContent.WidthAndHeight, Title = "Pano görünüm testi" };
        window.SetResourceReference(Window.BackgroundProperty, "PopupBackground"); window.SetResourceReference(Window.ForegroundProperty, "TextPrimary");
        var widget = new ClipboardWidget(); widget.UseHistory(history);
        var widgetWindow = new Window { Content = widget, SizeToContent = SizeToContent.WidthAndHeight };
        var options = new ClipboardSettingsWindow(history);
        void Check(bool ok, string text) { if (!ok) throw new Exception(text); Console.WriteLine("PASS: " + text); }
        void Click(DependencyObject parent, string label) => Descendants(parent).OfType<Button>().Single(button => Equals(button.Content, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            window.Show(); widgetWindow.Show(); widget.OnStart(); Pump();
            var first = new ClipItem { Kind = ClipKind.Text, Text = "Örnek kayıt A", Key = "t:Örnek kayıt A", SourceApp = "Editor" };
            history.Add(first); history.Add(new ClipItem { Kind = ClipKind.Text, Text = "Örnek kayıt B", Key = "t:Örnek kayıt B", SourceApp = "Editor" });
            Pump();
            Check(Descendants(view).OfType<TextBlock>().Any(text => text.Text == "Örnek kayıt A") && Descendants(widget).OfType<TextBlock>().Any(text => text.Text == "Örnek kayıt A"), "Panel ve masaüstü widget'ı aynı ortak geçmişi gösterir");
            var pin = Descendants(view).OfType<Button>().Last(button => Equals(button.ToolTip, "Sabitle")); pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(first.Pinned && !File.Exists(new ClipboardPinStore(root).FilePath), "Görünümde sabitleme varsayılan olarak yalnızca bellekte kalır");
            options.Show(); Pump();
            var checks = Descendants(options).OfType<CheckBox>().ToArray();
            Check(checks.Length == 6 && checks[1].IsChecked == false, "Kalıcı sabitleme seçeneği varsayılan kapalıdır");
            checks[1].IsChecked = true; checks[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Click(options, "Uygula");
            Check(File.Exists(new ClipboardPinStore(root).FilePath) && new ClipboardPinStore(root).Load().Count == 1 && new ClipboardPinStore(root).Load()[0].Text == "Örnek kayıt A", "Açık seçim ve Uygula sonrasında yalnızca sabit şifreli kaydedilir");
            Check(Descendants(view).OfType<TextBlock>().Any(text => text.Text.Contains("şifreli")), "Açık pano görünümü kalıcı kayıt durumunu anında gösterir");
            if (output is not null)
            {
                Directory.CreateDirectory(output); Save(options, Path.Combine(output, "clipboard-settings-dark.png")); Save(window, Path.Combine(output, "clipboard-history.png"));
                ThemeService.Apply(new AppSettings { CardColor = "#FFF7F7F7" }); Save(options, Path.Combine(output, "clipboard-settings-light.png")); ThemeService.Apply(settings);
            }
            checks[0].IsChecked = false; Click(options, "Uygula");
            Check(!history.Add(new ClipItem { Kind = ClipKind.Text, Text = "ignored", Key = "t:ignored", SourceApp = "Editor" }) && Descendants(widget).OfType<TextBlock>().Any(text => text.Text.Contains("duraklatıldı")), "Duraklatma hem paneli hem masaüstü kaynağını etkiler");
            checks[0].IsChecked = true; Click(options, "Uygula");
            var excluded = Descendants(options).OfType<TextBox>().Single(); excluded.Text = "Editor.exe"; Click(options, "Uygula");
            Check(history.Items.Count == 0 && !File.Exists(new ClipboardPinStore(root).FilePath) && !Descendants(widget).OfType<TextBlock>().Any(text => text.Text == "Örnek kayıt A"), "Hariç uygulama mevcut ortak kayıtları ve kalıcı sabiti temizler");
            excluded.Clear(); Click(options, "Uygula"); history.Add(first); history.TogglePin(first);
            void ConfirmDelete(bool yes)
            {
                bool done = false; var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                timer.Tick += (_, _) =>
                {
                    var confirm = app.Windows.OfType<Window>().FirstOrDefault(item => item.Title == "Pano geçmişini temizle");
                    if (confirm is null) return; timer.Stop();
                    var cancel = Descendants(confirm).OfType<Button>().Single(button => Equals(button.Content, "Vazgeç"));
                    Check(cancel.IsDefault, "Tümünü silme onayında varsayılan vazgeçtir");
                    if (yes) Click(confirm, "Temizle"); else confirm.DialogResult = false;
                    done = true;
                };
                timer.Start(); Click(options, "Tüm geçmişi ve kalıcı sabitleri temizle…"); timer.Stop(); if (!done) throw new Exception("Silme onayı açılmadı.");
            }
            ConfirmDelete(false);
            Check(history.Items.Count == 1 && File.Exists(new ClipboardPinStore(root).FilePath), "Silmekten vazgeçme sabit ve dosyayı korur");
            ConfirmDelete(true);
            Check(history.Items.Count == 0 && !File.Exists(new ClipboardPinStore(root).FilePath), "Onaylanan temizleme tüm ortak geçmişi ve dosyayı kaldırır");
            Check(GetClipboardSequenceNumber() == sequence, "Test boyunca gerçek Windows panosu değiştirilmedi");
        }
        finally { widget.OnStop(); options.Close(); widgetWindow.Close(); window.Close(); app.Shutdown(); Dispatcher.CurrentDispatcher.InvokeShutdown(); }
    }
    private static void Pump() { var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) }; timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; }; timer.Start(); Dispatcher.PushFrame(frame); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static void Save(Window window, string path) { window.UpdateLayout(); var image = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32); image.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); encoder.Save(file); }
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
}

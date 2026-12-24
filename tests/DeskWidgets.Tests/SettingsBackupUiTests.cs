using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeskWidgets.Core;

internal static class SettingsBackupUiTests
{
    public static void Run(string? snapshot)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            string root = Path.Combine(Path.GetTempPath(), "dw-backup-ui-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (var name in new[] { "Styles", "Panel", "Menu" }) app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{name}.xaml") });
                var settings = new AppSettings { FirstRunDone = true, TourDone = true, AutoSettingsBackup = false };
                ThemeService.Apply(settings);
                SettingsStore.SaveTo(settings, root);
                SettingsBackup.EnsureAutomatic(new AppSettings(), root);
                int restarts = 0;
                var manager = new WidgetManager(settings) { Restart = () => restarts++ };
                var window = new SettingsBackupWindow(manager, root); window.Show(); window.UpdateLayout();
                void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS: " + message); }
                var choices = Descendants(window).OfType<CheckBox>().ToArray();
                Check(choices.Length == 7 && choices.Take(4).All(box => box.IsChecked == true) && choices[4].IsChecked == false && choices[5].IsChecked == false, "Gerçek WPF ekranında kişisel seçenekler varsayılan kapalı");
                choices[1].IsChecked = false; choices[5].IsChecked = true;
                Check(choices[1].IsChecked == true, "Kişisel widget içeriği seçimi widget bölümünü de seçer");
                choices[1].IsChecked = false;
                Check(choices[5].IsChecked == false, "Widget seçimi kaldırılınca kişisel içerik de kaldırılır");
                choices[1].IsChecked = true;
                var list = Descendants(window).OfType<ListBox>().Single();
                Check(list.Items.Count == 1, "Yerel otomatik yedek listelenir");
                if (snapshot is not null)
                {
                    Directory.CreateDirectory(snapshot);
                    Save(window, Path.Combine(snapshot, "backup-dark.png"), 96);
                    foreach (double dpi in new[] { 120d, 144d, 192d }) Save(window, Path.Combine(snapshot, $"backup-{dpi}.png"), dpi);
                    ThemeService.Apply(new AppSettings { CardColor = "#FFF7F7F7" });
                    Save(window, Path.Combine(snapshot, "backup-light.png"), 96);
                    ThemeService.Apply(settings);
                }
                list.SelectedIndex = 0;
                var restore = Descendants(window).OfType<Button>().Single(button => Equals(button.Content, "Seçili yedeği geri yükle…"));
                restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                bool cancelTested = false;
                PumpUntil(() => cancelTested, () =>
                {
                    var confirm = app.Windows.OfType<Window>().FirstOrDefault(item => item.Title == "Ayarları geri yükle");
                    if (confirm is null) return;
                    var cancel = Descendants(confirm).OfType<Button>().Single(button => Equals(button.Content, "Vazgeç"));
                    Check(cancel.IsDefault && cancel.IsCancel, "Geri yüklemede güvenli varsayılan vazgeçtir");
                    cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); confirm.Close(); cancelTested = true;
                });
                PumpUntil(() => restore.IsEnabled);
                Check(restarts == 0 && !File.Exists(Path.Combine(root, "settings-restore.pending.json")), "Onay iptalinde ayarlar ve yeniden başlatma değişmez");
                restore.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                PumpUntil(() => restarts == 1, () =>
                {
                    var confirm = app.Windows.OfType<Window>().FirstOrDefault(item => item.Title == "Ayarları geri yükle");
                    if (confirm is null) return;
                    Descendants(confirm).OfType<Button>().Single(button => Equals(button.Content, "Geri yükle")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                });
                Check(File.Exists(Path.Combine(root, "settings-restore.pending.json")), "Onay sonrası işlem hazırlanır ve yeniden başlatma çağrılır");
                var restored = SettingsStore.LoadFrom(root);
                Check(restored.FirstRunDone && restored.TourDone && SettingsBackup.List(root).Count == 2, "Geri yükleme mevcut kullanıcı durumunu korur ve geri dönüş yedeği oluşturur");
                window.Close(); app.Shutdown();
            }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); failure?.Throw();
    }
    private static void PumpUntil(Func<bool> completed, Action? step = null)
    {
        var frame = new DispatcherFrame(); var deadline = DateTime.UtcNow.AddSeconds(10);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        timer.Tick += (_, _) => { step?.Invoke(); if (completed() || DateTime.UtcNow > deadline) frame.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(frame); timer.Stop();
        if (!completed()) throw new TimeoutException("WPF yedekleme işlemi tamamlanmadı.");
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private static void Save(Window window, string path, double dpi)
    {
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * dpi / 96), (int)Math.Ceiling(window.ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(path); encoder.Save(file);
    }
}

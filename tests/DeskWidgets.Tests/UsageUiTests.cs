using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeskWidgets.Core;
using DeskWidgets.Tools;

internal static class UsageUiTests
{
    public static void Run()
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (var resource in new[] { "Styles", "Panel", "Menu" })
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri($"pack://application:,,,/DeskWidgets;component/Themes/{resource}.xaml") });
                ThemeService.Apply(new AppSettings());
                int refreshes = 0;
                var view = new UsageDetailsView("Claude", () => refreshes++);
                var window = new Window { Content = view, SizeToContent = SizeToContent.WidthAndHeight };
                window.Show();
                var now = new DateTime(2026, 12, 23, 18, 0, 0);
                var snapshot = new RateLimitSnapshot(new(42, now.AddHours(2)), new(19, now.AddDays(2)), now);
                view.Update(snapshot, null, now, false);
                string Text() => string.Join("|", Descendants(view).OfType<TextBlock>().Select(t => t.Text));
                void Check(bool ok, string message) { if (!ok) throw new Exception(message); Console.WriteLine("PASS: " + message); }
                Check(Text().Contains("%42") && Text().Contains("23 Aralık Çarşamba 20:00") && Text().Contains("2 saat 0 dk kaldı"), "Gerçek WPF kartı yüzde, yerel tarih/saat ve kalan süre gösterir");
                var button = Descendants(view).OfType<Button>().Single();
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(refreshes == 1, "Yenile düğmesi geri çağrıyı çalıştırır");
                view.Update(snapshot, null, now, true);
                Check(!button.IsEnabled && Text().Contains("Güncelleniyor"), "Sorgu sırasında tekrar yenileme engellenir");
                view.Update(snapshot, "Sorgu sınırı", now, false, now.AddMinutes(10));
                Check(!button.IsEnabled && Text().Contains("18:10") && Text().Contains("Son bilinen"), "Sunucu bekleme süresi ve eski veri açıkça gösterilir");
                view.Update(snapshot, null, now.AddDays(3), false);
                Check(!Text().Contains("%42") && !Text().Contains("%19"), "Süresi dolmuş yüzdeler kartta gösterilmez");
                view.Update(null, "Giriş bulunamadı", now, false);
                Check(Text().Contains("Giriş bulunamadı") && Text().Contains("güncel veri yok"), "Eksik oturum ve veri güvenle gösterilir");
                window.Close(); app.Shutdown();
            }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join(); failure?.Throw();
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}

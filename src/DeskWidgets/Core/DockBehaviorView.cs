using System.Windows;
using System.Windows.Controls;

namespace DeskWidgets.Core;

internal sealed class DockBehaviorView : StackPanel
{
    public DockBehaviorView(AppSettings settings, Action changed)
    {
        Margin = new Thickness(0, 0, 8, 12);
        AddChoice(L.T("Son üç uygulama"), L.T("Son kullanılanları yalnızca bu oturumda tutar."),
            new[] { (L.T("Gizle"), 0d), (L.T("Göster"), 1d) },
            () => settings.DockShowRecent ? 1 : 0, value => settings.DockShowRecent = value == 1, changed);
        AddChoice(L.T("İkon büyümesi"), L.T("Fare yaklaşınca büyür. Kapalı seçeneği sıçrama ve kayma animasyonlarını kapatmaz."),
            new[] { (L.T("Kapalı"), 0d), ("%20", .2), ("%45", .45), ("%70", .7) },
            () => settings.DockMagnification, value => settings.DockMagnification = value, changed);
        AddChoice(L.T("Görünme gecikmesi"), L.T("Gizli Dock'u çağırmak için ekranın alt kenarında bekleme süresi."),
            new[] { (L.T("Anında"), 0d), (L.T("150 ms"), 150d), (L.T("300 ms"), 300d), (L.T("600 ms"), 600d) },
            () => settings.DockShowDelayMs, value => settings.DockShowDelayMs = (int)value, changed);
        AddChoice(L.T("Gizlenme gecikmesi"), L.T("Bir pencere Dock'un üstünü kapattığında, fare ayrıldıktan sonra bekleme süresi."),
            new[] { (L.T("Anında"), 0d), (L.T("300 ms"), 300d), (L.T("600 ms"), 600d), (L.T("1 sn"), 1000d), (L.T("1,5 sn"), 1500d) },
            () => settings.DockHideDelayMs, value => settings.DockHideDelayMs = (int)value, changed);
        AddChoice(L.T("Alt kenar boşluğu"), L.T("Ekranın alt kenarından uzaklık. Farklı ekran ölçeklerinde orantılı kalır."),
            new[] { ("0", 0d), ("6", 6d), ("12", 12d), ("24", 24d), ("40", 40d) },
            () => settings.DockBottomGap, value => settings.DockBottomGap = (int)value, changed);
        var background = new CheckBox { Content = L.T("Sabitlenmemiş arka plan uygulamalarını göster"), IsChecked = settings.DockShowBackgroundApps,
            Margin = new Thickness(0, 10, 0, 4) };
        background.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        background.Click += (_, _) => { settings.DockShowBackgroundApps = background.IsChecked == true; changed(); };
        Children.Add(background);
        Children.Add(Label(L.T("Kapattığında yalnızca penceresi olmayan, sabitlenmemiş simgeler gizlenir. Sabitlenen uygulamalar ve çalışma göstergeleri kalır; hiçbir uygulama kapatılmaz."), 11));
        var reset = new Button { Content = L.T("Dock davranışını sıfırla"), Style = (Style)Application.Current.FindResource("PanelButton"),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        reset.Click += (_, _) =>
        {
            settings.DockShowRecent = false; settings.DockMagnification = .45; settings.DockShowDelayMs = 0; settings.DockHideDelayMs = 0;
            settings.DockBottomGap = 6; settings.DockShowBackgroundApps = true; changed();
        };
        Children.Add(reset);
    }

    private void AddChoice(string title, string description, (string Name, double Value)[] options,
        Func<double> current, Action<double> set, Action changed)
    {
        var heading = Label(title, 14); heading.FontWeight = FontWeights.SemiBold;
        heading.Margin = new Thickness(0, 10, 0, 4); Children.Add(heading);
        Children.Add(Label(description, 11));
        var row = new WrapPanel();
        foreach (var (name, value) in options)
        {
            var button = new Button { Content = name, Style = (Style)Application.Current.FindResource("PanelButton"),
                Tag = Math.Abs(current() - value) < .001 ? "selected" : null };
            System.Windows.Automation.AutomationProperties.SetName(button, title + " · " + name);
            button.Click += (_, _) =>
            {
                set(value);
                foreach (var other in row.Children.OfType<Button>()) other.Tag = ReferenceEquals(button, other) ? "selected" : null;
                changed();
            };
            row.Children.Add(button);
        }
        Children.Add(row);
    }

    private static TextBlock Label(string text, double size)
    {
        var label = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        label.SetResourceReference(TextBlock.ForegroundProperty, size < 12 ? "TextSecondary" : "TextPrimary");
        return label;
    }
}

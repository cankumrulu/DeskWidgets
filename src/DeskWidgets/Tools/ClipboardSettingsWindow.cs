using System.Windows;
using System.Windows.Controls;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

internal sealed class ClipboardSettingsWindow : Window
{
    private static ClipboardSettingsWindow? _open;
    private readonly ClipboardHistoryService _history;
    private readonly ClipboardPreferences _draft;
    private readonly CheckBox _record;
    private readonly TextBox _excluded = new() { AcceptsReturn = true, Height = 72, MaxLength = 2000, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock _status = Text("", 12);
    internal static void Open(ClipboardHistoryService history)
    {
        if (_open is null) { _open = new(history); _open.Closed += (_, _) => _open = null; _open.Show(); }
        if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal; _open.Activate();
    }
    internal ClipboardSettingsWindow(ClipboardHistoryService history)
    {
        _history = history; _draft = history.Options;
        Title = L.T("Pano gizliliği ve saklama"); Width = 620; Height = 760; MinWidth = 480; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "PopupBackground"); SetResourceReference(ForegroundProperty, "TextPrimary"); SetResourceReference(FontFamilyProperty, "UiFont");
        SourceInitialized += (_, _) => DarkChrome.Apply(this);
        var root = new DockPanel(); var footer = new StackPanel { Margin = new Thickness(22, 10, 22, 16) };
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        footer.Children.Add(Text(L.T("Kapatılan türlerin ve hariç tutulan kaynakların mevcut kayıtları da kaldırılır; buna sabitler dahildir."), 11));
        var actions = new WrapPanel(); actions.Children.Add(Button(L.T("Uygula"), Apply)); actions.Children.Add(Button(L.T("Tüm geçmişi ve kalıcı sabitleri temizle…"), DeleteAll));
        footer.Children.Add(actions); footer.Children.Add(_status);
        var body = new StackPanel { Margin = new Thickness(22, 16, 22, 12) };
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); Content = root;
        body.Children.Add(Text(L.T("Panon üzerinde kontrol sende"), 21));
        body.Children.Add(Text(L.T("Varsayılan geçmiş yalnızca bellekte kalır. Seçenekleri düzenle, sonra Uygula'ya bas. Windows'un mevcut pano içeriği değiştirilmez."), 12));
        _record = Choice(L.T("Yeni kopyalananları kaydet"), history.Enabled, _ => { }); body.Children.Add(_record);
        body.Children.Add(Choice(L.T("Sabitleri uygulama kapandıktan sonra da koru"), _draft.PersistPinned, value => _draft.PersistPinned = value));
        body.Children.Add(Text(L.T("Yalnızca kendin sabitlediğin metin, bağlantı ve resimler Windows hesabına bağlı şifreli dosyaya yazılır. Kapattığında bu dosya silinir; mevcut sabitler oturum boyunca bellekte kalır. Pano içerikleri ayar yedeklerine dahil edilmez."), 11));
        AddChoices(body, "Metin ve bağlantı sınırı · sabitler hariç", new[] { ("15", 15), ("30", 30), ("60", 60), ("100", 100) }, () => _draft.MaxTextItems, value => _draft.MaxTextItems = value);
        AddChoices(body, "Resim sınırı · sabitler hariç", new[] { ("0", 0), ("3", 3), ("5", 5), ("10", 10) }, () => _draft.MaxImages, value => _draft.MaxImages = value);
        AddChoices(body, "Sabitleme sınırı", new[] { ("10", 10), ("20", 20), ("50", 50) }, () => _draft.MaxPins, value => _draft.MaxPins = value);
        body.Children.Add(Text(L.T("En fazla 5 resim sabiti. Kalıcı resim başına 2 MB, toplam kalıcı içerik 12 MB ile sınırlı."), 11));
        AddChoices(body, "Sabitsiz kayıtları sakla", new[] { (L.T("Oturum boyunca"), 0), (L.T("15 dakika"), 15), (L.T("1 saat"), 60), (L.T("1 gün"), 1440), (L.T("7 gün"), 10080) }, () => _draft.RetentionMinutes, value => _draft.RetentionMinutes = value);
        body.Children.Add(Text(L.T("Süre dolunca sabitlenmemiş kayıtlar yaklaşık bir dakika içinde temizlenir. Sabitler süre sınırından etkilenmez."), 11));
        body.Children.Add(Text(L.T("Kayıt türleri ve gizlilik"), 16));
        body.Children.Add(Choice(L.T("Metinleri al"), _draft.CaptureText, value => _draft.CaptureText = value));
        body.Children.Add(Choice(L.T("Bağlantıları al"), _draft.CaptureLinks, value => _draft.CaptureLinks = value));
        body.Children.Add(Choice(L.T("Resimleri al"), _draft.CaptureImages, value => _draft.CaptureImages = value));
        body.Children.Add(Choice(L.T("Kaynağı belirlenemeyen uygulamalardan kayıt alma"), _draft.IgnoreUnknownSource, value => _draft.IgnoreUnknownSource = value));
        body.Children.Add(Text(L.T("Hariç tutulacak uygulamalar"), 14));
        body.Children.Add(Text(L.T("Uygulamanın işlem adını satır satır yaz: ör. KeePassXC.exe veya 1Password.exe. Tam dosya yolu gerekmez. Kaynak her uygulamada belirlenemeyebilir; üstteki seçenek bilinmeyenleri de dışarıda bırakır."), 11));
        _excluded.Style = (Style)Application.Current.FindResource("CardTextBox"); _excluded.Text = string.Join(Environment.NewLine, _draft.ExcludedApps);
        System.Windows.Automation.AutomationProperties.SetName(_excluded, "Hariç tutulacak uygulamalar"); body.Children.Add(_excluded);
        body.Children.Add(Text(L.T("Uyguladığında kapatılan türlerin ve hariç tutulan kaynakların mevcut kayıtları da kaldırılır; buna sabitler dahildir. Parola yöneticilerinin “geçmişe alma” işaretlerine her zaman uyulur. Gizli içerik otomatik tahmin edilmez."), 11));
        _history.Changed += RefreshStatus; Closed += (_, _) => _history.Changed -= RefreshStatus; RefreshStatus();
    }
    private void Apply()
    {
        _draft.ExcludedApps = _excluded.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (!_history.ApplyOptions(_draft)) { RefreshStatus(); return; }
        _history.SetEnabled(_record.IsChecked == true); _status.Text = L.T("Pano tercihleri uygulandı. ") + _history.Status;
    }
    private void DeleteAll()
    {
        if (Dialogs.Confirm(this, L.T("Pano geçmişini temizle"), L.T("Bu geçmişteki tüm kayıtlar ve şifreli sabit dosyası silinsin mi? Windows panosu değişmez. Bu işlem geri alınamaz."), L.T("Temizle"), dangerous: true))
            _status.Text = _history.DeleteAll() ? L.T("Geçmiş ve kalıcı sabit dosyası temizlendi. Windows panosu değişmedi.") : _history.Status;
    }
    private void RefreshStatus() => _status.Text = _history.Status;
    private static void AddChoices(StackPanel panel, string title, (string Name, int Value)[] options, Func<int> current, Action<int> set)
    {
        panel.Children.Add(Text(title, 14)); var row = new WrapPanel();
        foreach (var (name, value) in options)
        {
            var button = Button(name, () => { }); button.Tag = current() == value ? "selected" : null;
            System.Windows.Automation.AutomationProperties.SetName(button, title + " · " + name);
            button.Click += (_, _) => { set(value); foreach (var other in row.Children.OfType<Button>()) other.Tag = ReferenceEquals(other, button) ? "selected" : null; };
            row.Children.Add(button);
        }
        panel.Children.Add(row);
    }
    private static CheckBox Choice(string text, bool value, Action<bool> set)
    {
        var label = Text(text, 12); label.Margin = new Thickness(0); var check = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 5, 0, 5) };
        check.SetResourceReference(Control.ForegroundProperty, "TextPrimary"); check.Click += (_, _) => set(check.IsChecked == true); return check;
    }
    private static TextBlock Text(string text, double size) { var label = new TextBlock { Text = L.T(text), FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) }; label.SetResourceReference(TextBlock.ForegroundProperty, size < 12 ? "TextSecondary" : "TextPrimary"); return label; }
    private static Button Button(string text, Action action) { var button = new Button { Content = text, Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(0, 0, 6, 4) }; button.Click += (_, _) => action(); return button; }
}

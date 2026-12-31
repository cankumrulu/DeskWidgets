using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace DeskWidgets.Core;

/// <summary>Yedekleri kullanıcıya inceletir; geri yükleme mevcut oturumu kapattıktan sonra uygulanır.</summary>
internal sealed class SettingsBackupWindow : Window
{
    private readonly WidgetManager _manager;
    private readonly string _folder;
    private readonly Action _save;
    private readonly CheckBox _dock = Choice(L.T("Dock ve Başlat paneli"), true);
    private readonly CheckBox _widgets = Choice(L.T("Widget düzenleri ve çalışma alanları"), true);
    private readonly CheckBox _appearance = Choice(L.T("Görünüm ve üst çubuk"), true);
    private readonly CheckBox _shortcuts = Choice(L.T("Klavye kısayolları"), true);
    private readonly CheckBox _calendar = Choice(L.T("Gizli takvim adreslerini de dahil et"), false);
    private readonly CheckBox _personal = Choice(L.T("Notlar, görevler, widget içerikleri, raf yolları, hatırlatıcılar ve kişisel komutlar/favoriler"), false);
    private readonly ListBox _backups = new() { Height = 100, Margin = new Thickness(0, 8, 0, 8) };
    private readonly TextBlock _status = Label("", 12);
    private readonly StackPanel _body = new() { Margin = new Thickness(24, 16, 24, 20) };
    private bool _busy;

    internal SettingsBackupWindow(WidgetManager manager, string? folder = null)
    {
        _manager = manager;
        _folder = folder ?? SettingsStore.Folder;
        _save = folder is null ? manager.Save : () => SettingsStore.SaveTo(manager.Settings, _folder);
        Title = L.T("Ayar yedekleri");
        Width = 590; Height = 720; MinWidth = 500; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "PopupBackground");
        SetResourceReference(ForegroundProperty, "TextPrimary");
        SetResourceReference(FontFamilyProperty, "UiFont");
        SourceInitialized += (_, _) => DarkChrome.Apply(this);
        Content = new ScrollViewer { Content = _body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _body.Children.Add(Label(L.T("Ayarların güvende"), 22));
        _body.Children.Add(Label(L.T("Dışa aktarmak veya geri yüklemek istediğin bölümleri seç. Geri yükleme uygulamayı yeniden başlatır."), 12));
        foreach (var choice in new[] { _dock, _widgets, _appearance, _shortcuts }) _body.Children.Add(choice);
        _body.Children.Add(Label(L.T("Kişisel bilgiler · isteğe bağlı"), 15));
        _body.Children.Add(_calendar); _body.Children.Add(_personal);
        _personal.Checked += (_, _) => _widgets.IsChecked = true;
        _widgets.Unchecked += (_, _) => _personal.IsChecked = false;
        _body.Children.Add(Label(L.T("Yedekler okunabilir JSON dosyalarıdır. Dock uygulama/klasör yollarını içerir. Gizli adresleri ve kişisel içerikleri yalnızca seçersen ekleriz; paylaşırken dikkat et. Pano, kullanım geçmişi, giriş bilgileri ve gerçek dosyalar dahil edilmez."), 11));
        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        actions.Children.Add(Button(L.T("Dışa aktar…"), Export));
        actions.Children.Add(Button(L.T("Dosyadan içe aktar…"), Import));
        _body.Children.Add(actions);
        _body.Children.Add(Label(L.T("Bu bilgisayardaki yedekler"), 16));
        var automatic = Choice(L.T("Otomatik yedekle · günde bir, son 10 gün"), manager.Settings.AutoSettingsBackup);
        automatic.Click += (_, _) => { manager.Settings.AutoSettingsBackup = automatic.IsChecked == true; _save(); RefreshList(); };
        _body.Children.Add(automatic);
        _body.Children.Add(Label(L.T("Otomatik yedekler kişisel içerik ve takvim adreslerini içermez. Geri yüklemeden önce değişecek bölümlerin geri dönüş yedeği de oluşturulur; bunlar otomatik silinmez."), 11));
        _backups.SetResourceReference(BackgroundProperty, "PopupBackground");
        _backups.SetResourceReference(ForegroundProperty, "TextPrimary");
        _body.Children.Add(_backups);
        _body.Children.Add(Button(L.T("Seçili yedeği geri yükle…"), RestoreSelected));
        _status.Margin = new Thickness(0, 12, 0, 0);
        _body.Children.Add(_status);
        RefreshList();
    }

    private BackupSelection Selection => new(_dock.IsChecked == true, _widgets.IsChecked == true,
        _appearance.IsChecked == true, _shortcuts.IsChecked == true, _calendar.IsChecked == true, _personal.IsChecked == true);

    internal static string Describe(BackupSelection selection) => string.Join(", ", new[]
    {
        selection.Dock ? "Dock / Başlat" : null, selection.Widgets ? "widget yerleşimleri" : null,
        selection.Appearance ? "görünüm" : null, selection.Shortcuts ? "kısayollar" : null,
        selection.Calendar ? "gizli takvim adresleri" : null, selection.Personal ? "kişisel içerikler" : null
    }.Where(text => text is not null));

    private async void Export()
    {
        if (_busy) return;
        var selection = Selection;
        if (!selection.Any) { _status.Text = L.T("Önce en az bir bölüm seç."); return; }
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = L.T("Ayar yedeğini kaydet"), Filter = "DeskWidgets ayar yedeği|*.dwbackup.json", DefaultExt = ".dwbackup.json", FileName = $"DeskWidgets-{DateTime.Now:yyyy-MM-dd-HHmm}.dwbackup.json", OverwritePrompt = true };
        if (dialog.ShowDialog(this) != true) return;
        await Run(async () =>
        {
            var document = SettingsBackup.Create(_manager.Settings, selection);
            await Task.Run(() => SettingsBackup.Write(dialog.FileName, document, overwrite: true));
            _status.Text = L.T("Yedek kaydedildi. Dahil edilenler: ") + Describe(selection) + ".";
        });
    }

    private void Import()
    {
        if (_busy) return;
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = L.T("DeskWidgets ayar yedeğini seç"), Filter = "DeskWidgets ayar yedeği|*.dwbackup.json|JSON dosyası|*.json", CheckFileExists = true };
        if (dialog.ShowDialog(this) == true) Restore(dialog.FileName);
    }

    private void RestoreSelected()
    {
        if (_busy) return;
        if (_backups.SelectedItem is ListBoxItem { Tag: string path }) Restore(path);
        else _status.Text = L.T("Önce listeden bir yedek seç.");
    }

    private async void Restore(string path)
    {
        await Run(async () =>
        {
            var document = await Task.Run(() => SettingsBackup.Read(path));
            var selection = SettingsBackup.Available(Selection, document.Selection);
            // Tüm doğrulamalar onay ekranından ve mevcut ayarlara dokunmadan önce yapılır.
            SettingsBackup.Merge(_manager.Settings, document, selection);
            var message = L.F($"Yedek: {document.CreatedUtc.LocalDateTime:d MMMM yyyy HH:mm}\n\nGeri yüklenecek: {Describe(selection)}.\n\nDiğer ayarların korunur. Mevcut içeriklerden yeni yerleşimde bulunmayanlar kaldırılmış widget'larda saklanır. Değişecek bölümlerin geri dönüş yedeği bu bilgisayarda tutulur.\n\nDeskWidgets şimdi yeniden başlatılsın mı?");
            if (selection.Calendar || selection.Personal) message += "\n\nSeçtiğin gizli adresler / kişisel içerikler hem uygulanır hem geri dönüş yedeğine dahil edilir.";
            if (!Dialogs.Confirm(this, L.T("Ayarları geri yükle"), message, L.T("Geri yükle"), dangerous: true))
            { _status.Text = L.T("Geri yükleme iptal edildi. Mevcut ayarlar değişmedi."); return; }
            OnboardingService.TryClose();
            SettingsBackup.StageRestore(_manager.Settings, document, selection, _folder);
            _manager.Restart();
        });
    }

    private async Task Run(Func<Task> action)
    {
        if (_busy) return;
        _busy = true; _body.IsEnabled = false;
        try { _status.Text = L.T("İşleniyor…"); await action(); RefreshList(); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            // JSON hataları gizli içeriğin bir kısmını içerebilir; ham hata kullanıcıya/günlüğe yazılmaz.
            _status.Text = ex is InvalidDataException ? ex.Message + L.T(" Mevcut ayarların korundu.") :
                L.T("İşlem tamamlanamadı. Dosyanın geçerli bir DeskWidgets yedeği olduğunu ve konuma erişilebildiğini kontrol et. Mevcut ayarların korundu.");
            Logger.Error("Ayar yedekleme: " + ex.GetType().Name, null);
        }
        finally { _busy = false; _body.IsEnabled = true; }
    }

    internal void RefreshList()
    {
        string? selected = (_backups.SelectedItem as ListBoxItem)?.Tag as string;
        _backups.Items.Clear();
        try
        {
            foreach (string path in SettingsBackup.List(_folder).OrderByDescending(File.GetLastWriteTimeUtc))
            {
                string kind = Path.GetFileName(path).StartsWith("auto-", StringComparison.Ordinal) ? "Otomatik" : "Geri dönüş";
                _backups.Items.Add(new ListBoxItem { Content = L.F($"{kind} · {File.GetLastWriteTime(path):d MMMM yyyy HH:mm}"), Tag = path });
            }
            _backups.SelectedItem = _backups.Items.OfType<ListBoxItem>().FirstOrDefault(item => Equals(item.Tag, selected));
            if (_backups.Items.Count == 0) _status.Text = L.T("Henüz yerel yedek yok. Otomatik yedekleme, ayarlar kaydedildiğinde çalışır.");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { _status.Text = L.T("Yerel yedek listesi okunamadı."); }
    }

    private static CheckBox Choice(string text, bool value)
    {
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        var choice = new CheckBox { Content = label, IsChecked = value, Margin = new Thickness(0, 6, 0, 6) };
        choice.SetResourceReference(ForegroundProperty, "TextPrimary");
        return choice;
    }
    private static TextBlock Label(string text, double size) => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) };
    private static Button Button(string text, Action click)
    {
        var button = new Button { Content = text, Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(0, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => click(); return button;
    }
}

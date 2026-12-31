using System.Windows;
using System.Windows.Controls;

namespace DeskWidgets.Core;

internal sealed class PersonalCommandsWindow : Window
{
    private readonly CommandLibrary _library;
    private readonly ListBox _commands = List(115), _targetsView = List(95), _favorites = List(90);
    private readonly TextBox _name = new() { MaxLength = 40, Margin = new Thickness(0, 4, 0, 8) };
    private readonly TextBlock _status = Text("", 12);
    private readonly List<CommandLink> _targets = new();
    private string? _editing;
    private bool _closed;
    private bool _picking;

    internal PersonalCommandsWindow(CommandEngine engine, CommandLink? seed = null)
    {
        _library = engine.Library;
        Title = L.T("Komutlarım"); Width = 620; Height = 760; MinWidth = 500; MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "PopupBackground"); SetResourceReference(ForegroundProperty, "TextPrimary"); SetResourceReference(FontFamilyProperty, "UiFont");
        SourceInitialized += (_, _) => DarkChrome.Apply(this);
        var panel = new StackPanel { Margin = new Thickness(22, 16, 22, 20) };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(Text(L.T("Kendi komutlarını oluştur"), 21));
        panel.Children.Add(Text(L.T("Tek hedef bir takma ad olur; birden fazla hedef aynı komutla açılır. Kaydetmek hiçbir şeyi açmaz. Komut kutusunda adını yazıp Enter'a bas."), 12));
        panel.Children.Add(_commands);
        _commands.SelectionChanged += (_, _) =>
        {
            if (_commands.SelectedItem is ListBoxItem { Tag: PersonalCommand item })
            { _editing = item.Id; _name.Text = item.Name; _targets.Clear(); _targets.AddRange(item.Targets); DrawTargets(); }
        };
        panel.Children.Add(Row(Button(L.T("Yeni komut"), New), Button(L.T("Seçili komutu sil"), Delete)));
        panel.Children.Add(Text(L.T("Takma ad / komut adı"), 13));
        _name.Style = (Style)Application.Current.FindResource("CardTextBox");
        System.Windows.Automation.AutomationProperties.SetName(_name, "Komut adı");
        panel.Children.Add(_name); panel.Children.Add(_targetsView);
        panel.Children.Add(Row(Button(L.T("Uygulama seç…"), PickApp), Button(L.T("Program dosyası…"), PickFile), Button(L.T("Klasör ekle…"), PickFolder), Button(L.T("Hedefi çıkar"), RemoveTarget)));
        panel.Children.Add(Row(Button(L.T("Komutu kaydet"), Save)));
        panel.Children.Add(Text(L.T("Favoriler"), 16)); panel.Children.Add(_favorites);
        panel.Children.Add(Row(Button(L.T("Seçili favoriyi kaldır"), RemoveFavorite)));
        var recents = new CheckBox { Content = L.T("Son kullanılanları bu bilgisayarda hatırla"), IsChecked = _library.Settings.CommandKeepRecents, Margin = new Thickness(0, 12, 0, 6) };
        recents.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        recents.Click += (_, _) => _library.SetKeepRecents(recents.IsChecked == true);
        panel.Children.Add(recents);
        panel.Children.Add(Text(L.T("En fazla 12 kayıt. Yalnızca açılan uygulama/dosya/klasör ve uygun komutlar saklanır; arama, not, hatırlatıcı ve pano metinleri kaydedilmez. Geçmiş yedeklere dahil edilmez."), 11));
        panel.Children.Add(Row(Button(L.T("Son kullanılanları temizle"), ClearRecents)));
        panel.Children.Add(_status);
        _library.Changed += Refresh;
        Closed += (_, _) => { _closed = true; _library.Changed -= Refresh; };
        Refresh();
        if (seed is not null) { _name.Text = seed.Name.Length > 40 ? seed.Name[..40] : seed.Name; AddTarget(seed); }
    }

    private void New() { _commands.SelectedIndex = -1; _editing = null; _name.Clear(); _targets.Clear(); DrawTargets(); _name.Focus(); _status.Text = L.T("Yeni komuta bir ad ve hedef ekle."); }
    private void Save()
    {
        try { var saved = _library.SavePersonal(_editing, _name.Text, _targets); _editing = saved.Id; _status.Text = L.T("Kaydedildi. Komut kutusunda “") + saved.Name + L.T("” yazarak açabilirsin."); }
        catch (InvalidDataException ex) { _status.Text = ex.Message; }
    }
    private void Delete()
    {
        if (_commands.SelectedItem is not ListBoxItem { Tag: PersonalCommand item }) { _status.Text = L.T("Silmek için bir komut seç."); return; }
        if (!Dialogs.Confirm(this, L.T("Komutu sil"), L.T("Yalnızca bu komut kaydı silinir; uygulama ve klasörlere dokunulmaz."), L.T("Sil"), dangerous: true)) return;
        _library.RemovePersonal(item.Id); New();
    }
    private void RemoveFavorite()
    {
        if (_favorites.SelectedItem is ListBoxItem { Tag: CommandReference reference }) _library.RemoveFavorite(reference);
        else _status.Text = L.T("Önce bir favori seç.");
    }
    private void ClearRecents()
    {
        if (Dialogs.Confirm(this, L.T("Son kullanılanlar"), L.T("Bu bilgisayardaki komut geçmişi temizlensin mi? Favorilerin ve kişisel komutların korunur."), L.T("Temizle"), dangerous: true))
        { _library.ClearRecents(); _status.Text = L.T("Son kullanılanlar temizlendi."); }
    }
    private void AddTarget(CommandLink target)
    {
        if (_targets.Any(item => item.Target.Equals(target.Target, StringComparison.OrdinalIgnoreCase))) { _status.Text = L.T("Bu hedef zaten ekli."); return; }
        if (_targets.Count >= CommandLibrary.TargetLimit) { _status.Text = L.T("Bir komutta en fazla 12 hedef olabilir."); return; }
        _targets.Add(target); DrawTargets();
    }
    private void DrawTargets()
    {
        _targetsView.Items.Clear(); foreach (var item in _targets) _targetsView.Items.Add(new ListBoxItem { Content = item.Name, ToolTip = item.Target, Tag = item });
    }
    private void RemoveTarget()
    {
        if (_targetsView.SelectedItem is ListBoxItem { Tag: CommandLink item }) { _targets.Remove(item); DrawTargets(); }
    }
    private async void PickApp()
    {
        if (_picking) return; _picking = true;
        try
        {
            _status.Text = L.T("Uygulamalar hazırlanıyor…");
            var apps = await AppIndex.GetAsync(); if (_closed) return;
            var search = new TextBox { Style = (Style)Application.Current.FindResource("CardTextBox"), Margin = new Thickness(0, 8, 0, 8) };
            var list = List(240); var content = new StackPanel(); content.Children.Add(search); content.Children.Add(list);
            void Filter() { list.Items.Clear(); foreach (var item in apps.Where(app => app.Name.Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).OrderBy(app => app.Name).Take(100)) list.Items.Add(new ListBoxItem { Content = item.Name, Tag = item }); }
            search.TextChanged += (_, _) => Filter(); Filter();
            var picker = Dialogs.Create(this, L.T("Uygulama seç"), L.T("Adını yaz ve listeden seç."), content, "Ekle", "Vazgeç", false);
            picker.Loaded += (_, _) => search.Focus();
            if (picker.ShowDialog() == true && list.SelectedItem is ListBoxItem { Tag: InstalledApp selected }) AddTarget(new(selected.Name, selected.Id));
            _status.Text = L.T("Seçilen hedefler yalnızca komut çalıştırıldığında açılır.");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        { _status.Text = L.T("Uygulama listesi alınamadı; program dosyası seçebilirsin."); }
        finally { _picking = false; }
    }
    private void PickFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = L.T("Program dosyası seç"), Filter = "Programlar|*.exe;*.lnk;*.appref-ms", Multiselect = true };
        if (dialog.ShowDialog(this) == true) foreach (var path in dialog.FileNames) AddTarget(new(Path.GetFileNameWithoutExtension(path), path));
    }
    private void PickFolder()
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = L.T("Birlikte açılacak klasörü seç"), UseDescriptionForTitle = true, ShowNewFolderButton = false };
        if (dialog.ShowDialog(new OwnerHandle(this)) == System.Windows.Forms.DialogResult.OK)
            AddTarget(new(Path.GetFileName(dialog.SelectedPath) is { Length: > 0 } name ? name : dialog.SelectedPath, dialog.SelectedPath));
    }
    private sealed class OwnerHandle(Window owner) : System.Windows.Forms.IWin32Window { public IntPtr Handle => new System.Windows.Interop.WindowInteropHelper(owner).Handle; }
    private void Refresh()
    {
        string? selected = (_commands.SelectedItem as ListBoxItem)?.Tag is PersonalCommand item ? item.Id : null;
        _commands.Items.Clear();
        foreach (var command in _library.Settings.PersonalCommands)
            _commands.Items.Add(new ListBoxItem { Content = command.Name + (command.Targets.Count == 1 ? L.T(" · Takma ad") : L.F($" · {command.Targets.Count} hedef")), Tag = command });
        _commands.SelectedItem = _commands.Items.OfType<ListBoxItem>().FirstOrDefault(entry => ((PersonalCommand)entry.Tag).Id == selected);
        _favorites.Items.Clear(); foreach (var reference in _library.Settings.CommandFavorites) _favorites.Items.Add(new ListBoxItem { Content = reference.Title, Tag = reference });
    }
    private static ListBox List(double height)
    {
        var list = new ListBox { Height = height, Margin = new Thickness(0, 4, 0, 8) };
        list.SetResourceReference(BackgroundProperty, "PopupBackground"); list.SetResourceReference(ForegroundProperty, "TextPrimary"); return list;
    }
    private static TextBlock Text(string text, double size) => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 8) };
    private static WrapPanel Row(params UIElement[] elements) { var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) }; foreach (var item in elements) row.Children.Add(item); return row; }
    private static Button Button(string text, Action action) { var button = new Button { Content = text, Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(0, 0, 6, 4) }; button.Click += (_, _) => action(); return button; }
}

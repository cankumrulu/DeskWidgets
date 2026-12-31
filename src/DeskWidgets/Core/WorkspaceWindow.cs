using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DeskWidgets.Core;

internal sealed class WorkspaceWindow : Window
{
    private static WorkspaceWindow? _open;
    private readonly WorkspaceService _service;
    private readonly StackPanel _profiles = new(), _choices = new();
    private readonly TextBox _name = new() { MaxLength = 40, Margin = new Thickness(0, 8, 0, 8) };
    private readonly CheckBox _openMissing = new() { Content = L.T("Kapalı uygulamaları da aç"), IsChecked = true, Margin = new Thickness(0, 8, 0, 8) };
    private readonly TextBlock _status = Text("", 12);
    private readonly ProgressBar _progress = new() { Height = 4, Margin = new Thickness(0, 8, 0, 8) };
    private readonly Button _cancel;
    private readonly List<CheckBox> _selection = new();
    private readonly List<Button> _actions = new();
    private bool _closed;

    public static void Open(WidgetManager manager)
    {
        if (_open is null) { _open = new WorkspaceWindow(manager.Workspaces); _open.Show(); }
        if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
        _open.Activate();
    }

    internal WorkspaceWindow(WorkspaceService service)
    {
        _service = service;
        Title = L.T("Çalışma alanları"); Width = 700; Height = 740; MinWidth = 540; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "PopupBackground"); SetResourceReference(ForegroundProperty, "TextPrimary"); SetResourceReference(FontFamilyProperty, "UiFont");
        SourceInitialized += (_, _) => DarkChrome.Apply(this);
        Loaded += (_, _) =>
        {
            var work = DisplayLayout.WorkArea(this);
            MinWidth = Math.Min(MinWidth, Math.Max(1, work.Width)); MinHeight = Math.Min(MinHeight, Math.Max(1, work.Height));
            MaxWidth = Math.Max(1, work.Width); MaxHeight = Math.Max(1, work.Height);
            Width = Math.Min(Width, MaxWidth); Height = Math.Min(Height, MaxHeight);
            var area = DisplayLayout.ForWindow(this).WorkingArea;
            var bounds = DisplayLayout.Bounds(this);
            DisplayLayout.Place(this, new System.Drawing.Rectangle(
                Math.Clamp(bounds.X, area.Left, Math.Max(area.Left, area.Right - bounds.Width)),
                Math.Clamp(bounds.Y, area.Top, Math.Max(area.Top, area.Bottom - bounds.Height)), bounds.Width, bounds.Height));
        };
        var body = new StackPanel { Margin = new Thickness(22, 16, 22, 20) };
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        body.Children.Add(Text(L.T("Pencerelerin yerini hatırla"), 22));
        body.Children.Add(Text(L.T("Uygulama, boyut, ekran ve büyütülmüş görünüm kaydedilir. Belge adları ve komut satırları kaydedilmez; dosyalar veya tarayıcı sekmeleri yeniden açılmaz."), 12));
        body.Children.Add(_openMissing);
        _openMissing.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
        body.Children.Add(Text(L.T("Kayıtlı çalışma alanları"), 16)); body.Children.Add(_profiles);
        body.Children.Add(_progress); body.Children.Add(_status);
        _cancel = Button(L.T("Geri yüklemeyi iptal et"), service.Cancel, action: false);
        body.Children.Add(Row(_cancel));
        body.Children.Add(Text(L.T("Açık pencerelerden yeni alan oluştur"), 16));
        body.Children.Add(Text(L.T("Kaydetmek istediğin pencereleri seç. Aynı uygulamanın pencereleri sınıf ve sıra ile eşleştirilir; belge bazında eşleştirme yapılmaz."), 12));
        body.Children.Add(Row(Button(L.T("Pencere listesini yenile"), RefreshWindows),
            Button(L.T("Tümünü seç"), () => { foreach (var choice in _selection.Take(WorkspaceService.WindowLimit)) choice.IsChecked = true; }),
            Button(L.T("Seçimi temizle"), () => { foreach (var choice in _selection) choice.IsChecked = false; })));
        body.Children.Add(new ScrollViewer { Content = _choices, MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _name.Style = (Style)Application.Current.FindResource("CardTextBox");
        System.Windows.Automation.AutomationProperties.SetName(_name, L.T("Çalışma alanı adı"));
        body.Children.Add(Text(L.T("Çalışma alanı adı"), 12)); body.Children.Add(_name);
        var save = Button(L.T("Seçilen pencereleri kaydet"), Save); save.Tag = "selected";
        body.Children.Add(Row(save));
        body.Children.Add(Text(L.T("Ekran bağlı değilse ana ekran kullanılır. Ek pencereleri uygulamanın kendi oturum geri yüklemesi açmalıdır. Yetkili veya yanıt vermeyen pencereler atlanabilir. Açılan uygulamalar iptal edildiğinde kapatılmaz."), 11));
        _service.Changed += OnChanged;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        Closed += (_, _) => { _closed = true; _service.Changed -= OnChanged; if (_open == this) _open = null; };
        RefreshWindows(); DrawProfiles(); UpdateState();
    }

    private void OnChanged()
    {
        if (_closed) return;
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(OnChanged)); return; }
        DrawProfiles(); UpdateState();
    }
    private void DrawProfiles()
    {
        // Remove buttons from the previous drawing so repeated progress updates retain no handlers.
        _actions.RemoveAll(button => Equals(button.Tag, "profile"));
        _profiles.Children.Clear();
        if (_service.Profiles.Count == 0) _profiles.Children.Add(Text(L.T("Henüz çalışma alanı yok. Aşağıdan pencere seçerek oluştur."), 12));
        foreach (var profile in _service.Profiles)
        {
            var card = new StackPanel { Margin = new Thickness(0, 8, 0, 8) };
            card.Children.Add(Text(profile.Name, 15));
            card.Children.Add(Text(L.F($"{profile.Windows.Count} pencere · {profile.Windows.Select(window => window.Monitor).Distinct().Count()} ekran"), 11));
            Button Action(string text, Action run) { var button = Button(text, run); button.Tag = "profile"; return button; }
            card.Children.Add(Row(Action(L.T("Geri yükle"), () => _ = Restore(profile.Id)),
                Action(L.T("Konumları güncelle"), () => Run(() => UpdatePositions(profile))),
                Action(L.T("Adını değiştir"), () => Run(() => Rename(profile))),
                Action(L.T("Sil"), () => Run(() => Delete(profile)))));
            _profiles.Children.Add(card);
        }
    }
    private void RefreshWindows()
    {
        Run(() =>
        {
            var selected = _selection.Where(choice => choice.IsChecked == true).Select(choice => ((WorkspaceCandidate)choice.Tag).Handle).ToHashSet();
            var candidates = _service.Capture();
            _choices.Children.Clear(); _selection.Clear();
            foreach (var candidate in candidates)
            {
                var label = new StackPanel();
                label.Children.Add(Text(L.F($"{candidate.AppName} · pencere {candidate.Slot + 1} · {candidate.Monitor}"), 12));
                if (candidate.Caption.Length > 0) label.Children.Add(Text(candidate.Caption, 11));
                var choice = new CheckBox { Content = label, Tag = candidate, IsChecked = selected.Contains(candidate.Handle), Margin = new Thickness(2, 4, 2, 4) };
                choice.SetResourceReference(Control.ForegroundProperty, "TextPrimary");
                System.Windows.Automation.AutomationProperties.SetName(choice, candidate.AppName + " " + (candidate.Slot + 1));
                _selection.Add(choice); _choices.Children.Add(choice);
            }
            if (candidates.Count == 0) _choices.Children.Add(Text(L.T("Kaydedilebilecek açık uygulama penceresi bulunamadı."), 12));
        });
    }
    private void Save() => Run(() =>
    {
        var existing = _service.Profiles.FirstOrDefault(profile => profile.Name.Equals(_name.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        if (existing is not null && !Dialogs.Confirm(this, L.T("Çalışma alanı"), L.F($"“{existing.Name}” çalışma alanının üzerine yazılsın mı?"), L.T("Üzerine yaz"))) return;
        _service.Save(_name.Text, _selection.Where(choice => choice.IsChecked == true).Select(choice => (WorkspaceCandidate)choice.Tag), existing?.Id);
        _status.Text = L.T("Çalışma alanı kaydedildi. Konumlar ve uygulamalar bu bilgisayarda saklanır.");
    });
    private void UpdatePositions(WorkspaceProfile profile)
    {
        var current = _service.Capture();
        var matches = profile.Windows.Select(saved => current.FirstOrDefault(window => window.Target.Equals(saved.Target, StringComparison.OrdinalIgnoreCase) && window.Slot == saved.Slot && window.WindowClass == saved.WindowClass)).ToArray();
        if (matches.Any(window => window is null)) throw new InvalidDataException(L.T("Bazı kayıtlı pencereler kapalı. Önce çalışma alanını aç veya yeni bir seçim kaydet."));
        _service.Save(profile.Name, matches.OfType<WorkspaceCandidate>(), profile.Id);
        _status.Text = L.T("Çalışma alanının konumları güncellendi.");
    }
    private void Rename(WorkspaceProfile profile)
    {
        var name = InputDialog.Show(this, L.T("Çalışma alanı adı"), L.T("Yeni ad:"), profile.Name);
        if (name is not null) _service.Rename(profile.Id, name);
    }
    private void Delete(WorkspaceProfile profile)
    {
        if (Dialogs.Confirm(this, L.T("Çalışma alanını sil"), L.F($"“{profile.Name}” silinsin mi? Uygulamalar ve dosyalar değişmez."), L.T("Sil"), dangerous: true)) _service.Remove(profile.Id);
    }
    private async Task Restore(string id)
    {
        try { await _service.RestoreAsync(id, _openMissing.IsChecked == true); }
        catch (Exception ex) when (ex is InvalidDataException or System.ComponentModel.Win32Exception or InvalidOperationException) { if (!_closed) _status.Text = ex.Message; }
        finally { if (!_closed) UpdateState(); }
    }
    private void Run(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException) { _status.Text = ex.Message; }
    }
    private void UpdateState()
    {
        foreach (var button in _actions) button.IsEnabled = !_service.Busy;
        _name.IsEnabled = _choices.IsEnabled = _openMissing.IsEnabled = !_service.Busy;
        _cancel.IsEnabled = _service.Busy;
        _cancel.Visibility = _service.Busy ? Visibility.Visible : Visibility.Collapsed;
        _progress.IsIndeterminate = _service.Busy;
        _progress.Visibility = _service.Busy ? Visibility.Visible : Visibility.Collapsed;
        if (_service.Status.Length > 0) _status.Text = _service.Status;
    }
    private Button Button(string text, Action click, bool action = true)
    {
        var button = new Button { Content = text, Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(0, 0, 6, 4) };
        button.Click += (_, _) => click(); if (action) _actions.Add(button); return button;
    }
    private static WrapPanel Row(params UIElement[] elements) { var row = new WrapPanel(); foreach (var element in elements) row.Children.Add(element); return row; }
    private static TextBlock Text(string text, double size)
    {
        var label = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 6) };
        label.SetResourceReference(TextBlock.ForegroundProperty, size <= 12 ? "TextSecondary" : "TextPrimary");
        return label;
    }
}

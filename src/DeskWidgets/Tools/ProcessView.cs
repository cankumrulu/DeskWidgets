using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Docking;

using DeskWidgets.Widgets.SystemMonitor;

namespace DeskWidgets.Tools;

/// <summary>Programlar paneli: arka planda sessizce çalışanlar ve tüm programlar; bellek, işlemci, kapat, gizle.</summary>
public sealed class ProcessView : UserControl
{
    private enum Mode { Background, All, Optimize, Startup, ScreenTime }
    private enum Sort { Memory, Cpu, Io, Network, Name }

    private readonly WidgetManager _manager;
    private readonly ProcessList _list = new();
    private readonly StackPanel _rows = new();
    private readonly TextBlock _summary = new() { FontSize = 11, Opacity = 0.65, Margin = new Thickness(2, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Button _backgroundTab;
    private readonly Button _allTab;
    private readonly Button _optimizeTab;
    private readonly Button _startupTab;
    private readonly Button _screenTab;
    private int _range = 1;
    private bool _confirmClear;
    private static readonly Dictionary<string, string> AppNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly StackPanel _allTools = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    private readonly TextBox _search = new() { Width = 200, Padding = new Thickness(8, 4, 8, 4), ToolTip = L.T("Program ara"), Style = (Style)Application.Current.FindResource("CardTextBox") };
    private List<ProcessGroup> _last = new();
    private sealed record LiveRow(Grid View, IReadOnlyList<int> Ids, Action<ProcessGroup> Update);
    private readonly Dictionary<(string Exe, Mode Mode, bool Hidden, bool Expandable, bool Open, bool Confirming, bool Window), LiveRow> _live = new();
    private Sort _sort = Sort.Memory;
    private bool _alsoStartup = true;
    private readonly HashSet<string> _expanded = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<int, (int Parent, string Name)> _parents = new();
    private readonly HashSet<string> _checkedExtra = new(StringComparer.OrdinalIgnoreCase);
    private bool _confirmAll;
    private Mode _mode = Mode.Background;
    private bool _showHidden;
    private string? _confirming;
    private int _readingStartup;
    private int _busy;

    /// <summary>Doğrudan "Ekran süresi" sekmesiyle açmak için (tepsi menüsü).</summary>
    public static bool OpenOnScreenTime { get; set; }

    public ProcessView(WidgetManager manager)
    {
        _manager = manager;
        if (OpenOnScreenTime) { _mode = Mode.ScreenTime; OpenOnScreenTime = false; }
        Width = 600;

        var title = new TextBlock { Text = L.T("Programlar"), FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        _backgroundTab = Tab(L.T("Arka planda"), () => SetMode(Mode.Background));
        _allTab = Tab(L.T("Tüm programlar"), () => SetMode(Mode.All));
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        tabs.Children.Add(_backgroundTab);
        _optimizeTab = Tab(L.T("Optimize et"), () => SetMode(Mode.Optimize));
        tabs.Children.Add(_allTab);
        tabs.Children.Add(_optimizeTab);
        _startupTab = Tab(L.T("Açılışta"), () => SetMode(Mode.Startup));
        tabs.Children.Add(_startupTab);
        _screenTab = Tab(L.T("Ekran süresi"), () => SetMode(Mode.ScreenTime));
        tabs.Children.Add(_screenTab);

        _allTools.Children.Add(_search);
        _allTools.Children.Add(new TextBlock { Text = L.T("Sırala:"), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.65, Margin = new Thickness(12, 0, 6, 0) });
        foreach (var (label, sort) in new[] { ("Bellek", Sort.Memory), ("İşlemci", Sort.Cpu), ("Disk", Sort.Io), ("Ağ", Sort.Network), ("Ad", Sort.Name) })
            _allTools.Children.Add(Tab(label, () => { _sort = sort; Render(_last); }));
        _search.TextChanged += (_, _) => Render(_last);

        var scroll = new ScrollViewer { Content = _rows, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 8, 0, 0) };
        var panel = new StackPanel();
        panel.Children.Add(title);
        panel.Children.Add(tabs);
        panel.Children.Add(_allTools);
        panel.Children.Add(scroll);
        panel.Children.Add(_summary);
        Content = panel;

        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { _timer.Start(); Refresh(); }
            else { _timer.Stop(); _live.Clear(); }
        };
        Unloaded += (_, _) => { _timer.Stop(); _live.Clear(); };
        _timer.Tick += (_, _) => Refresh();
        UpdateTabs();
    }

    private void SetMode(Mode mode)
    {
        _live.Clear();
        _mode = mode;
        _confirming = null;
        _confirmAll = false;
        UpdateTabs();
        Refresh();
    }

    private void UpdateTabs()
    {
        _backgroundTab.Opacity = _mode == Mode.Background ? 1 : 0.55;
        _allTab.Opacity = _mode == Mode.All ? 1 : 0.55;
        _optimizeTab.Opacity = _mode == Mode.Optimize ? 1 : 0.55;
        _startupTab.Opacity = _mode == Mode.Startup ? 1 : 0.55;
        _screenTab.Opacity = _mode == Mode.ScreenTime ? 1 : 0.55;
        _allTools.Visibility = _mode == Mode.All ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Refresh()
    {
        if (_mode == Mode.ScreenTime) { RenderScreenTime(); return; }
        if (_mode == Mode.Startup) { RefreshStartup(); return; }
        // Süreç taraması birkaç yüz ms sürebilir; arayüzü dondurmadan arka planda yap.
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var groups = await Task.Run(() => _list.Read());
            if (IsVisible) Render(groups);
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    private void Render(List<ProcessGroup> all)
    {
        _last = all;
        var hidden = _manager.Settings.HiddenProcesses;
        if (_mode == Mode.Optimize)
        {
            RenderOptimize(all, hidden);
            return;
        }
        if (_mode == Mode.Startup)
        {
            RefreshStartup();
            return;
        }
        if (_mode == Mode.ScreenTime)
        {
            RenderScreenTime();
            return;
        }
        string query = FileIndex.Fold(_search.Text);
        IEnumerable<ProcessGroup> shown = _mode == Mode.Background
            ? all.Where(g => !g.HasWindow && !ProcessList.IsInfrastructure(g.Exe) && (_showHidden || !hidden.Contains(g.Exe, StringComparer.OrdinalIgnoreCase)))
            : Sorted(all.Where(g => query.Length == 0 || FileIndex.Fold(g.Name).Contains(query) || FileIndex.Fold(g.Exe).Contains(query)
                || g.Hosts != null && FileIndex.Fold(g.Hosts).Contains(query))).Take(query.Length > 0 ? 60 : 40);
        var rows = shown.ToList();

        _rows.Children.Clear();
        _parents = _list.PrivateMemory
            ? _list.Samples.ToDictionary(p => p.Key, p => (p.Value.Parent, p.Value.Name))
            : ProcessTree.Snapshot();
        var launchers = _parents.Values.Select(p => p.Parent).ToHashSet();
        var stale = _live.Keys.ToHashSet();
        foreach (var group in rows)
        {
            bool expandable = group.Count > 1 || group.Ids.Any(launchers.Contains);
            bool open = expandable && _expanded.Contains(group.Exe);
            bool isHidden = hidden.Contains(group.Exe, StringComparer.OrdinalIgnoreCase);
            var key = (group.Exe, _mode, isHidden, expandable, open, _confirming == group.Exe, group.HasWindow);
            stale.Remove(key);
            if (!_live.TryGetValue(key, out var row) || !row.Ids.SequenceEqual(group.Ids))
                _live[key] = row = Row(group, isHidden, expandable, open);
            row.Update(group);
            _rows.Children.Add(row.View);
            if (open) AddTree(group);
        }
        foreach (var key in stale) _live.Remove(key);
        if (rows.Count == 0) _rows.Children.Add(new TextBlock { Text = L.T("Arka planda göze çarpan program yok."), Opacity = 0.6, Margin = new Thickness(2, 12, 0, 12) });

        long memory = all.Sum(g => g.Memory);
        int hiddenCount = _mode == Mode.Background ? all.Count(g => !g.HasWindow && !ProcessList.IsInfrastructure(g.Exe) && hidden.Contains(g.Exe, StringComparer.OrdinalIgnoreCase)) : 0;
        _summary.Inlines.Clear();
        var metric = _list.PrivateMemory
            ? (L.Language == "en" ? "Private RAM" : "Özel RAM")
            : (L.Language == "en" ? "Working set (includes shared memory)" : "Çalışma kümesi (paylaşılan bellek dahil)");
        _summary.Inlines.Add($"{metric} · {(L.Language == "en" ? "Listed apps" : "Programlar")} {ProcessList.Size(memory)} · DeskWidgets {ProcessList.Size(_list.OwnMemory)}  ");
        if (_mode == Mode.Background)
        {
            _summary.Inlines.Add(L.Language == "en" ? "System and helper processes hidden. " : "Sistem ve yardımcı süreçler gizli. ");
            if (hiddenCount > 0 || _showHidden)
            {
                var toggle = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(_showHidden ? "Gizlediklerimi sakla" : $"Gizlediklerim ({hiddenCount})")) { Cursor = Cursors.Hand };
                toggle.Click += (_, _) => { _showHidden = !_showHidden; Refresh(); };
                _summary.Inlines.Add(toggle);
            }
        }
    }

    private IEnumerable<ProcessGroup> Sorted(IEnumerable<ProcessGroup> groups) => _sort switch
    {
        Sort.Cpu => groups.OrderByDescending(g => g.Cpu).ThenByDescending(g => g.Memory),
        Sort.Io => groups.OrderByDescending(g => g.Io).ThenByDescending(g => g.Memory),
        Sort.Network => groups.OrderByDescending(g => g.Connections).ThenByDescending(g => g.Memory),
        Sort.Name => groups.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
        _ => groups.OrderByDescending(g => g.Memory),
    };

    /// <summary>Görevleri ve mağaza uygulamalarını okumak zaman alır; arka planda yapılır.</summary>
    private async void RefreshStartup()
    {
        if (Interlocked.Exchange(ref _readingStartup, 1) == 1) return;
        try
        {
            var entries = await Task.Run(StartupApps.Read);
            if (_mode == Mode.Startup) RenderStartup(entries);
        }
        finally
        {
            Interlocked.Exchange(ref _readingStartup, 0);
        }
    }

    private void RenderStartup(List<StartupEntry> entries)
    {
        _rows.Children.Clear();
        _rows.Children.Add(new TextBlock
        {
            Text = L.T("Bilgisayar açılınca kendiliğinden başlayan programlar. Kapattığın program silinmez; yalnızca açılışta başlamaz, istediğin zaman geri açarsın."),
            TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Opacity = 0.7, Margin = new Thickness(2, 4, 8, 6),
        });
        foreach (var entry in entries)
        {
            var grid = new Grid { Height = 40, Margin = new Thickness(0, 1, 6, 1), Background = Brushes.Transparent, ToolTip = entry.Command };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = new Image { Width = 22, Height = 22, Source = (entry.Icon ?? entry.Exe) is { Length: > 0 } picture ? ShellIcon.Fit(ShellIcon.Get(picture), 22) : null, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = entry.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(new TextBlock { Text = entry.Source + (!entry.CanToggle ? L.T(" · buradan değiştirilemez") : entry.NeedsAdmin ? L.T(" · yönetici izni sorar") : ""), FontSize = 10.5, Opacity = 0.55, TextTrimming = TextTrimming.CharacterEllipsis });
            var toggle = new Button
            {
                Content = entry.Enabled ? L.T("Açık") : L.T("Kapalı"),
                ToolTip = entry.CanToggle ? (entry.Enabled ? L.T("Açılışta başlamasın") : L.T("Açılışta başlasın")) : L.T("Kuruluş ilkesi ya da kayıt adı izin vermiyor"),
                Style = (Style)Application.Current.FindResource("PanelButton"),
                MinWidth = 64, IsEnabled = entry.CanToggle, Opacity = entry.Enabled ? 1 : 0.6,
            };
            toggle.Click += async (_, _) =>
            {
                toggle.IsEnabled = false;
                if (!await Task.Run(() => StartupApps.SetEnabled(entry, !entry.Enabled)))
                    ToastWindow.Show(L.T("Değiştirilemedi"), entry.NeedsAdmin ? L.T("Yönetici izni verilmedi ya da kayıt değiştirilemedi.") : L.T("Bu başlangıç kaydı değiştirilemedi."));
                RefreshStartup();
            };
            Grid.SetColumn(text, 1);
            Grid.SetColumn(toggle, 2);
            foreach (UIElement element in new UIElement[] { icon, text, toggle }) grid.Children.Add(element);
            _rows.Children.Add(grid);
        }
        int on = entries.Count(e => e.Enabled);
        _summary.Inlines.Clear();
        _summary.Inlines.Add($"{entries.Count} kayıt, {on} tanesi açılışta başlıyor.");
    }

    private void RenderScreenTime()
    {
        var screen = ScreenTime.Shared;
        var today = DateTime.Now.Date;
        var accent = new SolidColorBrush(Color.FromRgb(0x4C, 0xA3, 0xFF));
        _rows.Children.Clear();

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 4, 0, 8) };
        foreach (var (label, range) in new[] { ("Bugün", 1), ("Son 7 gün", 7) })
        {
            var button = Tab(label, () => { _range = range; RenderScreenTime(); });
            button.Opacity = _range == range ? 1 : 0.55;
            bar.Children.Add(button);
        }
        var recording = _manager.Settings.ScreenTimeEnabled;
        var toggle = Tab(recording ? L.T("Kaydı durdur") : L.T("Kaydı başlat"), () =>
        {
            _manager.Settings.ScreenTimeEnabled = !_manager.Settings.ScreenTimeEnabled;
            _manager.Save();
            RenderScreenTime();
        });
        bar.Children.Add(toggle);
        var clear = Tab(_confirmClear ? L.T("Eminim, sil") : L.T("Verileri sil"), () =>
        {
            if (!_confirmClear)
            {
                _confirmClear = true;
                RenderScreenTime();
                var reset = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                reset.Tick += (_, _) => { reset.Stop(); _confirmClear = false; if (_mode == Mode.ScreenTime) RenderScreenTime(); };
                reset.Start();
                return;
            }
            _confirmClear = false;
            screen.Clear();
            RenderScreenTime();
        });
        if (_confirmClear) clear.Foreground = Brushes.IndianRed;
        bar.Children.Add(clear);
        _rows.Children.Add(bar);

        var top = screen.Top(today, _range);
        int active = top.Sum(p => p.Value);
        int idle = 0;
        for (int i = 0; i < _range; i++) idle += screen.Day(today.AddDays(-i)).Idle;

        _rows.Children.Add(new TextBlock
        {
            Text = ScreenTime.Format(active),
            FontSize = 30, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 0),
        });
        _rows.Children.Add(new TextBlock
        {
            Text = (_range == 1 ? L.T("bugün ekran başında") : L.T("son 7 günde ekran başında")) + (idle > 0 ? L.F($" · {ScreenTime.Format(idle)} boşta") : ""),
            Opacity = 0.65, FontSize = 11.5, Margin = new Thickness(2, 0, 0, 10),
        });

        if (_range == 7)
        {
            var days = Enumerable.Range(0, 7).Select(i => today.AddDays(i - 6)).ToList();
            var totals = days.Select(d => screen.Day(d).Active).ToList();
            int max = Math.Max(1, totals.Max());
            var chart = new Grid { Height = 118, Margin = new Thickness(2, 0, 6, 12) };
            for (int i = 0; i < 7; i++)
            {
                chart.ColumnDefinitions.Add(new ColumnDefinition());
                var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 4, 0) };
                column.Children.Add(new TextBlock { Text = totals[i] > 0 ? ScreenTime.Format(totals[i]) : "", FontSize = 10, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center });
                column.Children.Add(new Border
                {
                    Height = Math.Max(totals[i] > 0 ? 3 : 1, 70.0 * totals[i] / max),
                    Background = days[i] == today ? accent : new SolidColorBrush(Color.FromArgb(0x90, 0x4C, 0xA3, 0xFF)),
                    CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 2, 0, 3),
                });
                column.Children.Add(new TextBlock
                {
                    Text = days[i].ToString("ddd", L.Culture),
                    FontSize = 10.5, Opacity = days[i] == today ? 1 : 0.6, HorizontalAlignment = HorizontalAlignment.Center,
                });
                Grid.SetColumn(column, i);
                chart.Children.Add(column);
            }
            _rows.Children.Add(chart);
        }

        if (top.Count == 0)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = recording ? L.T("Henüz kayıt yok. Bir süre bilgisayarı kullandıkça burada görünür.") : L.T("Kayıt durdurulmuş."),
                Opacity = 0.6, Margin = new Thickness(2, 6, 0, 12),
            });
        }
        int best = top.Count > 0 ? top[0].Value : 1;
        foreach (var (exe, seconds) in top.Take(12))
        {
            var grid = new Grid { Height = 40, Margin = new Thickness(0, 1, 6, 1), ToolTip = exe };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            int goal = ScreenGoals.Minutes(_manager.Settings.ScreenGoals, exe);
            // Hedef günlüktür: 7 günlük görünümde de bugünkü süreyle karşılaştırılır.
            bool over = goal > 0 && screen.Day(today).Apps.Where(p => ScreenGoals.Key(p.Key) == ScreenGoals.Key(exe)).Sum(p => p.Value) >= goal * 60;
            var target = new Button
            {
                Content = goal > 0 ? L.F($"Hedef {ScreenTime.Format(goal * 60)}") : L.T("Hedef"),
                ToolTip = L.T("Günlük süre hedefi: aşınca bir kez haber verilir. Değiştirmek için tıkla."),
                Style = (Style)Application.Current.FindResource("PanelButton"), FontSize = 11, MinWidth = 86,
                Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = goal > 0 ? 1 : 0.55,
            };
            var path = exe;
            target.Click += (_, _) =>
            {
                ScreenGoals.Cycle(_manager.Settings.ScreenGoals, path);
                _manager.Settings.ScreenGoalsWarned.RemoveAll(w => w.EndsWith("|" + ScreenGoals.Key(path), StringComparison.Ordinal));
                _manager.Save();
                RenderScreenTime();
            };
            var icon = new Image { Width = 22, Height = 22, Source = ShellIcon.Fit(ShellIcon.Get(exe), 22), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = AppName(exe), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var share = new Grid { Height = 4, Margin = new Thickness(0, 4, 0, 0) };
            double fraction = Math.Clamp((double)seconds / best, 0.02, 1);
            share.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fraction, GridUnitType.Star) });
            share.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - fraction + 0.0001, GridUnitType.Star) });
            share.Children.Add(new Border { Background = over ? Brushes.IndianRed : accent, CornerRadius = new CornerRadius(2) });
            text.Children.Add(share);
            var time = new TextBlock { Text = ScreenTime.Format(seconds), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 };
            Grid.SetColumn(text, 1);
            Grid.SetColumn(time, 2);
            Grid.SetColumn(target, 3);
            if (over) time.Foreground = Brushes.IndianRed;
            foreach (UIElement element in new UIElement[] { icon, text, time, target }) grid.Children.Add(element);
            _rows.Children.Add(grid);
        }

        _summary.Inlines.Clear();
        _summary.Inlines.Add("Yalnızca program adı ve süre tutulur; pencere başlığı ya da içerik kaydedilmez. Veri bu bilgisayarda kalır. 2 dakika giriş olmazsa \"boşta\" sayılır.");
    }

    public static string AppName(string exe)
    {
        if (AppNames.TryGetValue(exe, out var cached)) return cached;
        string name = Path.GetFileNameWithoutExtension(exe);
        try
        {
            var description = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileDescription;
            if (!string.IsNullOrWhiteSpace(description) && description.Length <= 40) name = description.Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return AppNames[exe] = Core.AppNames.Clean(name);
    }

    private string? Suggestion(ProcessGroup group) => ProcessList.SuggestionFor(group.Exe, _manager.Settings.SuggestedProcesses);

    private bool IsSelected(ProcessGroup group) =>
        Suggestion(group) is not null ? !ProcessList.IsKept(_manager.Settings.KeptProcesses, group.Exe) : _checkedExtra.Contains(group.Exe);

    private void RenderOptimize(List<ProcessGroup> all, List<string> hidden)
    {
        // Gizlediklerin korunur (listeye girmez); pencereli programlara dokunulmaz.
        var candidates = all.Where(g => !g.HasWindow && !ProcessList.IsInfrastructure(g.Exe) && !hidden.Contains(g.Exe, StringComparer.OrdinalIgnoreCase)).ToList();
        var suggested = candidates.Where(g => Suggestion(g) is not null).ToList();
        var others = candidates.Except(suggested).ToList();

        _rows.Children.Clear();
        _rows.Children.Add(new TextBlock
        {
            Text = L.T("İşaretli olanlar DeskWidgets'ın yerini tuttuğu ya da çoğu kişi için gereksiz programlar. Hiçbiri sormadan kapanmaz; işareti kaldırarak koruyabilirsin."),
            TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Opacity = 0.7, Margin = new Thickness(2, 4, 8, 6),
        });
        var startupBox = new CheckBox { Content = L.T("Bilgisayar açılınca da başlamasınlar"), IsChecked = _alsoStartup, Margin = new Thickness(2, 0, 0, 8) };
        startupBox.Click += (_, _) => _alsoStartup = startupBox.IsChecked == true;
        _rows.Children.Add(startupBox);
        var settings = _manager.Settings;
        _rows.Children.Add(MemoryAlertRow());
        if (settings.LastOptimized.Count + settings.LastOptimizedStartup.Count > 0) _rows.Children.Add(UndoRow());
        var week = OptimizeUndo.Week(settings.OptimizeHistory, DateTime.Now);
        if (week.Times > 0)
            _rows.Children.Add(new TextBlock
            {
                Text = L.F($"Son 7 günde: {week.Times} optimizasyon, {week.Programs} program kapatıldı, ölçülen {ProcessList.Size(week.Freed)} bellek boşaldı."),
                TextWrapping = TextWrapping.Wrap, FontSize = 11.5, Opacity = 0.7, Margin = new Thickness(2, 0, 8, 8),
            });
        if (suggested.Count == 0) _rows.Children.Add(new TextBlock { Text = L.T("Önerilecek gereksiz program yok, makine temiz."), Opacity = 0.6, Margin = new Thickness(2, 6, 0, 6) });
        foreach (var group in suggested) _rows.Children.Add(CheckRow(group, Suggestion(group)!));
        if (others.Count > 0)
        {
            _rows.Children.Add(new TextBlock { Text = L.T("Diğer arka plan programları (işaretlersen onlar da kapanır)"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Opacity = 0.75, Margin = new Thickness(2, 12, 0, 4) });
            foreach (var group in others) _rows.Children.Add(CheckRow(group, "Arka planda çalışıyor"));
        }

        var chosen = candidates.Where(IsSelected).ToList();
        long freed = chosen.Sum(g => g.Memory);
        _summary.Inlines.Clear();
        _summary.Inlines.Add($"{chosen.Count} program seçili, yaklaşık {ProcessList.Size(freed)} bellek boşalır. ");
        var go = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(_confirmAll ? "Emin misin? Kapatmak için tekrar tıkla" : "Seçilenleri kapat")) { Cursor = Cursors.Hand };
        go.Click += async (_, _) =>
        {
            if (chosen.Count == 0) return;
            if (!_confirmAll)
            {
                _confirmAll = true;
                var reset = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                reset.Tick += (_, _) => { reset.Stop(); if (_confirmAll) { _confirmAll = false; Refresh(); } };
                reset.Start();
                Refresh();
                return;
            }
            _confirmAll = false;
            var usedBefore = (long)(SystemStats.ReadMemory()?.Used ?? 0);
            var done = chosen.Where(g => ProcessList.Close(g) > 0).Select(g => g.Exe).ToList();
            int closed = done.Count;
            var disabled = new List<string>();
            if (_alsoStartup)
                foreach (var entry in StartupApps.Read().Where(e => e.Enabled && e.CanToggle && !e.NeedsAdmin && chosen.Any(g => e.Runs(g.Exe))))
                    if (StartupApps.SetEnabled(entry, false)) disabled.Add(OptimizeUndo.Key(entry));
            int startup = disabled.Count;
            if (closed + startup > 0)
            {
                (_manager.Settings.LastOptimized, _manager.Settings.LastOptimizedStartup) = (done, disabled);
                _manager.Save();
            }
            Refresh();

            // Kapanan programların belleği hemen geri dönmez; kısa süre sonra ölçülür.
            await Task.Delay(3000);
            var real = OptimizeUndo.Measured(usedBefore, (long)(SystemStats.ReadMemory()?.Used ?? 0), freed);
            if (closed > 0)
            {
                OptimizeUndo.Record(_manager.Settings.OptimizeHistory, new OptimizeRecord(DateTime.Now, closed, real));
                _manager.Save();
            }
            var result = real > 0 ? $"ölçülen {ProcessList.Size(real)} bellek boşaldı." : "bellek kullanımında ölçülebilir bir düşüş olmadı.";
            ToastWindow.Show(L.T("Optimize edildi"), L.F($"{closed} program kapatıldı, {result}") + (startup > 0 ? L.F($" {startup} tanesi açılışta da başlamayacak (Açılışta sekmesinden geri açılır).") : ""));
            Refresh();
        };
        _summary.Inlines.Add(go);
    }

    private UIElement MemoryAlertRow()
    {
        var settings = _manager.Settings;
        var row = new WrapPanel { Margin = new Thickness(2, 0, 0, 8) };
        var limit = new Button
        {
            Content = settings.MemoryAlertGb > 0 ? L.F($"Bellek uyarısı: {settings.MemoryAlertGb} GB") : L.T("Bellek uyarısı: kapalı"),
            ToolTip = L.T("Bir program bu kadar bellek tutunca \"kapatılsın mı?\" diye sorulur. Değiştirmek için tıkla."),
            Style = (Style)Application.Current.FindResource("PanelButton"),
        };
        limit.Click += (_, _) =>
        {
            settings.MemoryAlertGb = settings.MemoryAlertGb switch { 0 => 1, 1 => 2, 2 => 4, 4 => 8, _ => 0 };
            _manager.Save();
            Refresh();
        };
        row.Children.Add(limit);
        if (settings.MemoryAlertIgnored.Count > 0)
        {
            var reset = new Button
            {
                Content = L.F($"Sorulmayanları sıfırla ({settings.MemoryAlertIgnored.Count})"),
                ToolTip = string.Join("\n", settings.MemoryAlertIgnored),
                Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(6, 0, 0, 0),
            };
            reset.Click += (_, _) =>
            {
                settings.MemoryAlertIgnored.Clear();
                _manager.Save();
                Refresh();
            };
            row.Children.Add(reset);
        }
        return row;
    }

    private UIElement UndoRow()
    {
        var closed = _manager.Settings.LastOptimized;
        var undo = new Button
        {
            Content = L.T("Geri al"), Style = (Style)Application.Current.FindResource("PanelButton"), MinWidth = 70,
            ToolTip = L.T("Kapatılan programları yeniden başlatır, açılış kayıtlarını geri açar"),
        };
        undo.Click += async (_, _) =>
        {
            undo.IsEnabled = false;
            // Kopyalar üzerinde çalışılır; ayar listeleri yalnızca arayüz iş parçacığında değişir.
            var programs = closed.ToList();
            var startup = _manager.Settings.LastOptimizedStartup.ToList();
            var count = programs.Count;
            var failed = await Task.Run(() => OptimizeUndo.Restore(programs, startup));
            (_manager.Settings.LastOptimized, _manager.Settings.LastOptimizedStartup) = (programs, startup);
            _manager.Save();
            ToastWindow.Show(L.T("Geri alındı"), L.F($"{count - failed} program yeniden başlatıldı.") + (failed > 0 ? L.F($" {failed} tanesi başlatılamadı.") : ""));
            Refresh();
        };
        var row = new DockPanel { Margin = new Thickness(2, 0, 8, 8), ToolTip = closed.Count > 0 ? string.Join("\n", closed.Select(Path.GetFileName)) : null };
        DockPanel.SetDock(undo, Dock.Right);
        row.Children.Add(undo);
        row.Children.Add(new TextBlock
        {
            Text = closed.Count > 0 ? L.F($"Son optimizasyonda {closed.Count} program kapatıldı.") : L.T("Son optimizasyonda açılış kayıtları kapatıldı."),
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, FontSize = 12,
        });
        return row;
    }

    private UIElement CheckRow(ProcessGroup group, string reason)
    {
        var box = new CheckBox { IsChecked = IsSelected(group), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        bool suggested = Suggestion(group) is not null;
        box.Click += (_, _) =>
        {
            bool on = box.IsChecked == true;
            if (suggested)
            {
                ProcessList.Keep(_manager.Settings.KeptProcesses, group.Exe, !on);
                _manager.Save();
            }
            else { if (on) _checkedExtra.Add(group.Exe); else _checkedExtra.Remove(group.Exe); }
            _confirmAll = false;
            Refresh();
        };
        var icon = new Image { Width = 22, Height = 22, Source = ShellIcon.Fit(ShellIcon.Get(group.Exe), 22), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = group.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = reason, FontSize = 10.5, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis });
        var memory = new TextBlock { Text = ProcessList.Size(group.Memory), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(8, 0, 6, 0) };

        var grid = new Grid { Height = 40, Margin = new Thickness(0, 1, 6, 1), Background = Brushes.Transparent, ToolTip = group.Exe };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(icon, 1);
        Grid.SetColumn(text, 2);
        Grid.SetColumn(memory, 3);
        foreach (UIElement element in new UIElement[] { box, icon, text, memory }) grid.Children.Add(element);

        // Hazır listedekiler için kural gerekmez; kendi eklediğin kural buradan kaldırılır.
        var own = ProcessList.IsKept(_manager.Settings.SuggestedProcesses, group.Exe);
        if (own || !suggested)
        {
            var rule = new Button
            {
                Content = own ? L.T("Kuralı kaldır") : L.T("Her zaman öner"),
                ToolTip = own ? L.T("Bu programı artık önerme") : L.T("Her açtığında işaretli öneri olarak gelsin (kendiliğinden kapatılmaz)"),
                Style = (Style)Application.Current.FindResource("PanelButton"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
            };
            rule.Click += (_, _) =>
            {
                ProcessList.Keep(_manager.Settings.SuggestedProcesses, group.Exe, !own);
                ProcessList.Keep(_manager.Settings.KeptProcesses, group.Exe, false);
                _checkedExtra.Remove(group.Exe);
                _manager.Save();
                _confirmAll = false;
                Refresh();
            };
            Grid.SetColumn(rule, 4);
            grid.Children.Add(rule);
        }
        return grid;
    }

    /// <summary>Açılan satırın altındaki süreçler: kim kimi başlattıysa o kadar girintili.</summary>
    private void AddTree(ProcessGroup group)
    {
        var nodes = ProcessTree.Build(group.Ids, _parents, ProcessTree.StartedBefore);
        var own = group.Ids.ToHashSet();
        foreach (var node in nodes.Take(60))
        {
            if (!_list.Samples.TryGetValue(node.Id, out var sample)) continue;
            long memory = sample.Memory;

            var line = new Grid { Height = 22, Margin = new Thickness(34 + Math.Min(node.Depth, 5) * 16, 0, 12, 0), Opacity = own.Contains(node.Id) ? 0.8 : 0.6, Background = Brushes.Transparent };
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.Children.Add(new TextBlock { Text = L.F($"{(node.Depth > 0 ? "└ " : "")}{node.Name} · {node.Id}"), FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            var size = new TextBlock { Text = ProcessList.Size(memory), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(size, 1);
            line.Children.Add(size);
            _rows.Children.Add(line);
        }
        if (nodes.Count > 60) _rows.Children.Add(new TextBlock { Text = L.F($"… {nodes.Count - 60} süreç daha"), FontSize = 11, Opacity = 0.55, Margin = new Thickness(34, 2, 0, 4) });
    }

    private LiveRow Row(ProcessGroup group, bool isHidden, bool expandable, bool open)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 6, 2), Height = 40, Background = Brushes.Transparent };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new Image { Width = 24, Height = 24, Source = ShellIcon.Fit(ShellIcon.Get(group.Exe), 24), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);

        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new TextBlock { Text = group.Name, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold });
        var details = new TextBlock
        {
            FontSize = 10.5, Opacity = 0.55, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        name.Children.Add(details);
        if (expandable)
        {
            name.Background = Brushes.Transparent;
            name.Cursor = Cursors.Hand;
            name.ToolTip = (open ? L.T("Alt süreçleri gizle") : L.T("Alt süreçleri göster")) + "\n" + group.Exe;
            name.MouseLeftButtonUp += (_, _) =>
            {
                if (!_expanded.Remove(group.Exe)) _expanded.Add(group.Exe);
                Render(_last);
            };
        }
        grid.ToolTip = group.Exe;
        grid.ContextMenu = RowMenu(group);

        var memory = new TextBlock { Text = ProcessList.Size(group.Memory), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Typography = { NumeralAlignment = FontNumeralAlignment.Tabular } };
        var cpu = new TextBlock { Text = $"%{group.Cpu:0}", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Opacity = group.Cpu >= 1 ? 0.95 : 0.45, Margin = new Thickness(0, 0, 8, 0) };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        bool confirming = _confirming == group.Exe;
        var close = new Button
        {
            Content = confirming ? L.T("Eminim") : L.T("Kapat"),
            ToolTip = group.HasWindow ? L.T("Kapatma isteği gönderir (kaydedilmemiş iş için sorabilir)") : L.T("Arka plandaki programı sonlandırır"),
            Style = (Style)Application.Current.FindResource("PanelButton"),
            MinWidth = 60,
        };
        if (confirming) close.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x7A));
        close.Click += (_, _) =>
        {
            // Yanlışlıkla tıklamaya karşı iki adım: ilk tık onay ister, 4 sn içinde ikinci tık kapatır.
            if (_confirming != group.Exe)
            {
                _confirming = group.Exe;
                var exe = group.Exe;
                var reset = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                reset.Tick += (_, _) => { reset.Stop(); if (_confirming == exe) { _confirming = null; Refresh(); } };
                reset.Start();
                Refresh();
                return;
            }
            _confirming = null;
            ProcessList.Close(group);
            Refresh();
        };
        actions.Children.Add(close);

        if (_mode == Mode.Background)
        {
            var hide = new Button
            {
                Content = isHidden ? L.T("Göster") : L.T("Gizle"),
                ToolTip = isHidden ? L.T("Arka plan listesinde tekrar göster") : L.T("Bu programı arka plan listesinden gizle (kapatmaz)"),
                Style = (Style)Application.Current.FindResource("PanelButton"),
                Margin = new Thickness(4, 0, 0, 0),
            };
            hide.Click += (_, _) =>
            {
                var list = _manager.Settings.HiddenProcesses;
                if (isHidden) list.RemoveAll(p => p.Equals(group.Exe, StringComparison.OrdinalIgnoreCase));
                else list.Add(group.Exe);
                _manager.Save();
                Refresh();
            };
            actions.Children.Add(hide);
        }

        Grid.SetColumn(name, 1);
        Grid.SetColumn(memory, 2);
        Grid.SetColumn(cpu, 3);
        Grid.SetColumn(actions, 4);
        foreach (UIElement element in new UIElement[] { icon, name, memory, cpu, actions }) grid.Children.Add(element);
        if (isHidden) grid.Opacity = 0.55;
        var prefix = (expandable ? open ? "▾ " : "▸ " : "") + L.F($"{group.Count} süreç");
        return new LiveRow(grid, group.Ids, current =>
        {
            group = current;
            details.Text = prefix + (current.Hosts != null ? " · " + current.Hosts :
                current.HasWindow ? L.T(" · pencereli") : L.T(" · arka planda")) + ProcessList.Activity(current);
            if (current.Hosts != null) details.ToolTip = current.Hosts;
            memory.Text = ProcessList.Size(current.Memory);
            cpu.Text = $"%{current.Cpu:0}";
            cpu.Opacity = current.Cpu >= 1 ? 0.95 : 0.45;
        });
    }

    private ContextMenu RowMenu(ProcessGroup group)
    {
        var menu = new ContextMenu();
        var open = new MenuItem { Header = L.T("Dosya konumunu aç") };
        open.Click += (_, _) => System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{group.Exe}\"");
        var copy = new MenuItem { Header = L.T("Yolu kopyala") };
        copy.Click += (_, _) => Clipboard.SetText(group.Exe);
        var kill = new MenuItem { Header = L.T("Zorla sonlandır…") };
        kill.Click += (_, _) =>
        {
            if (!Dialogs.Confirm(null, L.T("Zorla sonlandır"), L.F($"{group.Name} ({group.Count} süreç) hemen sonlandırılsın mı?\nKaydedilmemiş işler kaybolur."), L.T("Sonlandır"), "Vazgeç", dangerous: true)) return;
            foreach (var id in group.Ids)
            {
                try { using var process = System.Diagnostics.Process.GetProcessById(id); process.Kill(); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            Refresh();
        };
        menu.Items.Add(open);
        menu.Items.Add(copy);
        menu.Items.Add(new Separator());
        menu.Items.Add(kill);
        return menu;
    }

    private static Button Tab(string text, Action click)
    {
        var button = new Button { Content = text, Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(0, 0, 6, 0) };
        button.Click += (_, _) => click();
        return button;
    }
}

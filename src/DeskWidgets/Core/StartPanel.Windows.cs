using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DeskWidgets.Tools;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

/// <summary>Windows Başlat menüsünün alışılmış işleri: sabitlenen grupları, uygulama menüsü, harfle atlama, hesap, güç ve klasörler.</summary>
public sealed partial class StartPanel
{
    /// <summary>Alt şeritte gösterilebilen klasörler.</summary>
    private static readonly (string Key, string Name, string Glyph, string Target)[] FolderShortcuts =
    {
        ("documents", "Belgeler", "\uE8A5", "shell:Personal"),
        ("downloads", "İndirilenler", "\uE896", "shell:Downloads"),
        ("pictures", "Resimler", "\uE91B", "shell:My Pictures"),
        ("music", "Müzik", "\uE8D6", "shell:My Music"),
        ("videos", "Videolar", "\uE714", "shell:My Video"),
        ("profile", "Kişisel klasör", "\uE77B", "shell:Profile"),
        ("network", "Ağ", "\uE968", "shell:NetworkPlacesFolder"),
    };

    private string? _group;

    private static readonly (string Name, string? Glyph)[] GroupGlyphs =
    [
        ("Uygulama ikonları", null), ("Oyun", "\uE7FC"), ("İş", "\uE821"), ("Müzik", "\uE8D6"),
        ("İnternet", "\uE774"), ("Kod", "\uE943"), ("Yıldız", "\uE734"),
    ];

    // ---- Sabitlenen grupları ----

    /// <summary>Gruplar açılmış halde bütün sabitlenenler.</summary>
    public static IEnumerable<DockItem> Flatten(IEnumerable<DockItem> pins) =>
        pins.SelectMany(p => p.Children is null ? new[] { p } : p.Children.ToArray());

    /// <summary>Kimliği verilen öğeyi listeden ya da grubundan çıkarır; boşalan grup silinir.</summary>
    public static DockItem? Remove(List<DockItem> pins, string id)
    {
        for (int i = 0; i < pins.Count; i++)
        {
            if (pins[i].Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                var found = pins[i];
                pins.RemoveAt(i);
                return found;
            }
            if (pins[i].Children?.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) is { } child)
            {
                var rest = pins[i].Children!.Where(c => c != child).ToList();
                if (rest.Count == 0) pins.RemoveAt(i);
                else pins[i] = pins[i] with { Children = rest };
                return child;
            }
        }
        return null;
    }

    /// <summary>Sabitlenen bir öğeyi grubun içine taşır; grup yoksa <paramref name="name"/> adıyla o öğenin yerinde açılır.</summary>
    public static void AddToGroup(List<DockItem> pins, DockItem item, string groupId, string name = "")
    {
        if (item.Children is not null) return; // Grup grubun içine girmez.
        int at = pins.FindIndex(p => p.Id == item.Id);
        var moved = Remove(pins, item.Id) ?? item;
        int group = pins.FindIndex(p => p.Id == groupId);
        if (group >= 0)
            pins[group] = pins[group] with { Children = pins[group].Children!.Append(moved).ToList() };
        else
            pins.Insert(at < 0 ? pins.Count : Math.Min(at, pins.Count), new DockItem(name, groupId) { Renamed = true, Children = new List<DockItem> { moved } });
    }

    private FrameworkElement GroupView(DockItem group)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        panel.Children.Add(Header(group.Label,
            Link(L.T("Adını değiştir"), () => Rename(group)),
            Link(L.T("‹  Geri"), () => { _group = null; Render(); })));
        var grid = new WrapPanel();
        foreach (var child in group.Children!) grid.Children.Add(Tile(child));
        _first = grid.Children.Count > 0 ? grid.Children[0] : null;
        panel.Children.Add(grid);
        return Scroll(panel);
    }

    /// <summary>Grubun karosu: içindeki ilk dört ikon.</summary>
    private static FrameworkElement GroupIcon(DockItem group, double size)
    {
        if (group.Glyph is { Length: > 0 } glyph)
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 5), Background = ThemeService.Tone("#24FFFFFF"), Child = Glyph(glyph, size * .5) };
        var grid = new UniformGrid { Columns = 2, Rows = 2 };
        foreach (var child in group.Children!.Take(4)) grid.Children.Add(AppIcon(child.Id, size / 2 - 4));
        return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 5), Background = ThemeService.Tone("#24FFFFFF"), Child = grid, Padding = new Thickness(2) };
    }

    private void Rename(DockItem item)
    {
        string? name = null;
        Pick(() => (name = InputDialog.Show(this, L.T("Başlat"), L.T("Yeni ad:"), item.Label)) is not null);
        if (string.IsNullOrWhiteSpace(name)) return;
        ChangePins(pins =>
        {
            for (int i = 0; i < pins.Count; i++)
            {
                if (pins[i].Id == item.Id) pins[i] = pins[i] with { Name = name.Trim(), Renamed = true };
                else if (pins[i].Children is { } children && children.Any(c => c.Id == item.Id))
                    pins[i] = pins[i] with { Children = children.Select(c => c.Id == item.Id ? c with { Name = name.Trim(), Renamed = true } : c).ToList() };
            }
        });
    }

    // ---- Uygulama menüsü ----

    /// <summary>Öğenin diskteki programı ya da dosyası; bilinmiyorsa null (Mağaza uygulamaları).</summary>
    private string? TargetOf(string id)
    {
        if (File.Exists(id) || Directory.Exists(id)) return id;
        var target = _apps.FirstOrDefault(a => a.Id == id)?.Target;
        return !string.IsNullOrEmpty(target) && File.Exists(target) ? target : null;
    }

    private static bool Runnable(string path) => Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".lnk" or ".bat" or ".cmd" or ".msc";

    private ContextMenu Menu(DockItem item)
    {
        var menu = new ContextMenu();
        // İçerik açılırken kurulur: sabitleme durumu ve uygulama listesi o andaki gibi olur.
        menu.Items.Add(new MenuItem());
        menu.Opened += (_, _) => Fill(menu, item);
        return menu;
    }

    private void Fill(ContextMenu menu, DockItem item)
    {
        menu.Items.Clear();
        void Add(ItemsControl to, string header, Action click)
        {
            var entry = new MenuItem { Header = header };
            entry.Click += (_, _) => click();
            to.Items.Add(entry);
        }

        if (item.Children is null) AddRecent(menu, item.Id);

        var pins = Pins();
        bool top = pins.Any(p => p.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase));
        var parent = pins.FirstOrDefault(p => p.Children?.Any(c => c.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase)) == true);
        bool pinned = top || parent is not null;
        bool group = item.Children is not null;

        Add(menu, group ? "Grubu kaldır" : pinned ? "Sabitlemeyi kaldır" : "Başlat'a sabitle",
            () => ChangePins(list => { if (pinned) Remove(list, item.Id); else list.Add(item); }));
        if (top && pins.FindIndex(p => p.Id == item.Id) > 0)
            Add(menu, "Başa taşı", () => ChangePins(list =>
            {
                if (Remove(list, item.Id) is { } moved) list.Insert(0, moved);
            }));
        if (parent is not null)
            Add(menu, "Gruptan çıkar", () => ChangePins(list =>
            {
                if (Remove(list, item.Id) is { } moved) list.Add(moved);
            }));
        if (top && !group)
        {
            var into = new MenuItem { Header = L.T("Gruba ekle") };
            foreach (var other in pins.Where(p => p.Children is not null))
                Add(into, other.Label, () => ChangePins(list => AddToGroup(list, item, other.Id)));
            Add(into, "Yeni grup…", () =>
            {
                string? name = null;
                Pick(() => (name = InputDialog.Show(this, L.T("Başlat"), L.T("Grubun adı:"), "Grup")) is not null);
                if (!string.IsNullOrWhiteSpace(name))
                    ChangePins(list => AddToGroup(list, item, "group:" + Guid.NewGuid().ToString("N"), name.Trim()));
            });
            menu.Items.Add(into);
        }
        if (pinned || group) Add(menu, "Adını değiştir…", () => Rename(item));
        if (group)
        {
            var icons = new MenuItem { Header = L.T("Grup simgesi") };
            foreach (var (name, glyph) in GroupGlyphs)
                Add(icons, L.T(name), () => ChangePins(list =>
                {
                    int at = list.FindIndex(p => p.Id == item.Id);
                    if (at >= 0) list[at] = list[at] with { Glyph = glyph };
                }));
            menu.Items.Add(icons);
        }
        if (group) return;

        menu.Items.Add(new Separator());
        var target = TargetOf(item.Id);
        if (target is not null && Runnable(target))
            Add(menu, "Yönetici olarak çalıştır", () => Run(() => Start(target, elevated: true)));
        if (target is not null)
            Add(menu, "Dosya konumunu aç", () => Run(() => Start("explorer.exe", $"/select,\"{target}\"")));
        var dock = _manager!.Settings.DockItems;
        if (dock is not null && !dock.Any(d => d.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase)))
            Add(menu, "Dock'a sabitle", () =>
            {
                dock.Add(new DockItem(item.Label, item.Id));
                _manager.Save();
            });
        // Kaldırma Windows'un kendi sayfasında yapılır; buradan hiçbir şey silinmez.
        bool onDisk = File.Exists(item.Id) || Directory.Exists(item.Id);
        if (onDisk && !Runnable(item.Id)) Add(menu, "Telefona gönder (QR)", () => Run(() => DeskWidgets.Tools.PhoneShare.ShowFor(item.Id)));
        if (!onDisk || Runnable(item.Id))
            Add(menu, "Kaldır (Windows ayarları)", () => Run(() => Start("ms-settings:appsfeatures")));
    }

    /// <summary>Uygulamanın son açtığı dosyalar (atlama listesi), menünün en üstünde.</summary>
    private void AddRecent(ContextMenu menu, string id)
    {
        var app = _apps.FirstOrDefault(a => a.Id == id || (a.Target.Length > 0 && a.Target.Equals(id, StringComparison.OrdinalIgnoreCase)));
        // Sabitlenen dosya ve klasörlerin atlama listesi olmaz.
        if (app is null && (Directory.Exists(id) || File.Exists(id) && !Runnable(id))) return;
        var files = JumpList.Get(app?.Id ?? id, 6);
        if (files.Count == 0) return;

        var program = TargetOf(app?.Id ?? id);
        if (program is not null && !program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) program = null;
        menu.Items.Add(new MenuItem { Header = L.T("Son açılanlar"), IsEnabled = false });
        foreach (var path in files)
        {
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
            // Alt çizgi menüde kısayol harfi sayılmasın diye çiftlenir.
            var entry = new MenuItem { Header = (name.Length == 0 ? path : name.Length > 48 ? name[..45] + "…" : name).Replace("_", "__"), ToolTip = path };
            entry.Click += (_, _) => Run(() =>
            {
                // Dosya, listesinde durduğu programla açılır; program bilinmiyorsa varsayılanla.
                if (program is null) Start(path);
                else Start(program, $"\"{path}\"");
            });
            menu.Items.Add(entry);
        }
        menu.Items.Add(new Separator());
    }

    /// <summary>"Sık kullanılanlar" ve "Son dosyalar"daki öğe ayrıca listeden gizlenebilir.</summary>
    private ContextMenu Suggestion(DockItem item)
    {
        var menu = Menu(item);
        menu.Opened += (_, _) =>
        {
            var hide = new MenuItem { Header = L.T("Bu listeden kaldır") };
            hide.Click += (_, _) =>
            {
                (_manager!.Settings.StartHidden ??= new()).Add(item.Id);
                _manager.Save();
                Render();
            };
            menu.Items.Add(hide);
        };
        return menu;
    }

    private static bool IsHidden(string id) => _manager!.Settings.StartHidden?.Contains(id, StringComparer.OrdinalIgnoreCase) == true;

    // ---- Tüm uygulamalar ----

    private FrameworkElement AllApps()
    {
        var panel = new DockPanel { Margin = new Thickness(0, 0, 12, 0) };
        var header = Header("Tüm uygulamalar", Link(L.T("‹  Geri"), () => { _allApps = false; Render(); }));
        DockPanel.SetDock(header, Dock.Top);
        panel.Children.Add(header);

        var list = new StackPanel();
        var scroll = Scroll(list);
        var letters = new Dictionary<string, FrameworkElement>();
        var waiting = new Dictionary<string, List<Border>>(StringComparer.OrdinalIgnoreCase);

        // Harfe basınca harf tablosu açılır, seçilen harfe atlanır.
        void Jump()
        {
            var table = new WrapPanel();
            foreach (var (letter, heading) in letters)
            {
                var button = new Button { Content = new TextBlock { Text = letter, FontSize = 16 }, Width = 46, Height = 46, Style = FlatStyle, HorizontalContentAlignment = HorizontalAlignment.Center };
                button.Click += (_, _) =>
                {
                    scroll.Content = list;
                    scroll.UpdateLayout();
                    scroll.ScrollToVerticalOffset(heading.TranslatePoint(new Point(), list).Y);
                };
                table.Children.Add(button);
            }
            scroll.Content = table;
        }

        void Entry(InstalledApp app)
        {
            var item = new DockItem(app.Name, app.Id);
            var holder = new Border { Width = 24, Height = 24 };
            var name = IconName(item.Id);
            if (!waiting.TryGetValue(name, out var holders)) waiting[name] = holders = new List<Border>();
            holders.Add(holder);
            var row = Row(app.Name, "", holder, () => Run(() => Launch(item.Id)));
            row.ContextMenu = Menu(item);
            list.Children.Add(row);
            _first ??= row;
        }

        var added = RecentApps.Get(_apps, 3);
        if (added.Count > 0)
        {
            list.Children.Add(Heading(L.T("Son eklenenler"), new Thickness(6, 4, 0, 2)));
            foreach (var app in added) Entry(app);
        }

        string current = "";
        foreach (var app in _apps.OrderBy(a => a.Name, StringComparer.Create(Tr, true)))
        {
            var first = app.Name.Length > 0 && char.IsLetter(app.Name[0]) ? app.Name[..1].ToUpper(Tr) : "#";
            if (first != current)
            {
                var letter = Link(current = first, Jump);
                letter.HorizontalAlignment = HorizontalAlignment.Left;
                letter.ToolTip = L.T("Harfe atla");
                list.Children.Add(letter);
                letters.TryAdd(first, letter);
            }
            Entry(app);
        }
        if (_apps.Count == 0) list.Children.Add(Hint(L.T("Uygulamalar okunuyor…")));
        panel.Children.Add(scroll);
        // Yüzlerce ikon arayüzde okunursa panel takılır; arka planda okunup geldikçe yerine konur.
        if (waiting.Count > 0)
            DeskWidgets.Docking.ShellIcon.LoadInBackground(waiting.Keys.ToList(), (name, source) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
            {
                if (_closing) return;
                foreach (var holder in waiting[name]) holder.Child = Picture(source, 24);
            }));
        return panel;
    }

    // ---- Alt şerit: hesap, klasörler, güç ----

    private static ContextMenu Popup(params (string Header, Action Click)[] entries)
    {
        var menu = new ContextMenu();
        foreach (var (header, click) in entries)
        {
            var entry = new MenuItem { Header = header };
            entry.Click += (_, _) => click();
            menu.Items.Add(entry);
        }
        return menu;
    }

    private FrameworkElement Footer()
    {
        var bar = new DockPanel { LastChildFill = false };
        Button Add(Dock side, string glyph, string tip, Action click)
        {
            var button = new Button { Content = glyph, ToolTip = tip, Width = 34, Height = 34, FontSize = 14, Style = (Style)Application.Current.FindResource("IconButton") };
            button.Click += (_, _) => click();
            DockPanel.SetDock(button, side);
            bar.Children.Add(button);
            return button;
        }

        var initial = new TextBlock { Text = Environment.UserName[..1].ToUpper(Tr), FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var avatar = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Child = initial, Margin = new Thickness(0, 0, 9, 0) };
        avatar.SetResourceReference(Border.BackgroundProperty, "Accent");
        initial.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
        var who = new StackPanel { Orientation = Orientation.Horizontal };
        who.Children.Add(avatar);
        who.Children.Add(new TextBlock { Text = Environment.UserName, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 });
        var account = new Button { Content = who, Style = FlatStyle, Padding = new Thickness(4, 3, 10, 3), Margin = new Thickness(0, 0, 8, 0), ToolTip = L.T("Hesap") };
        account.ContextMenu = Popup(
            ("Hesap ayarları", () => Run(() => Start("ms-settings:yourinfo"))),
            ("Kilitle", () => Run(() => LockWorkStation())),
            ("Kullanıcı değiştir", () => Run(() => Start("tsdiscon.exe"))),
            ("Oturumu kapat", () => Run(() => Power("Oturum kapatılsın mı?", "/l"))));
        account.Click += (_, _) => { account.ContextMenu.PlacementTarget = account; account.ContextMenu.IsOpen = true; };
        DockPanel.SetDock(account, Dock.Left);
        bar.Children.Add(account);

        Add(Dock.Left, "\uE8B7", "Dosya Gezgini", () => Run(() => Start("explorer.exe")));
        foreach (var folder in FolderShortcuts.Where(f => Look.Folders.Contains(f.Key)))
            Add(Dock.Left, folder.Glyph, folder.Name, () => Run(() => Start("explorer.exe", folder.Target)));
        Add(Dock.Left, "\uE713", "Windows ayarları", () => Run(() => Start("ms-settings:")));
        Add(Dock.Left, "\uE71D", "Widget paneli", () => Run(() => PanelWindow.Open(_manager!)));
        // Paneli kapatmadan özelleştirme sayfasına geçer.
        Add(Dock.Left, "\uE790", "Paneli özelleştir", () =>
        {
            _customizing = !_customizing;
            _search.Clear();
            Render();
        });

        // Sağdan sola eklenir.
        Add(Dock.Right, "\uE7E8", "Bilgisayarı kapat", () => Run(() => Power("Bilgisayar kapatılsın mı?", "/s /t 0")));
        var restart = Add(Dock.Right, "\uE777", "Yeniden başlat (sağ tık: gelişmiş başlatma)", () => Run(() => Power("Bilgisayar yeniden başlatılsın mı?", "/r /t 0")));
        restart.ContextMenu = Popup(("Gelişmiş başlatma seçenekleriyle yeniden başlat", () => Run(() => Power("Bilgisayar yeniden başlatılıp gelişmiş başlatma ekranı açılsın mı?", "/r /o /t 0"))));
        Add(Dock.Right, "\uF3B1", "Oturumu kapat", () => Run(() => Power("Oturum kapatılsın mı?", "/l")));
        if (IsPwrHibernateAllowed())
            Add(Dock.Right, "\uE823", "Hazırda beklet", () => Run(() => Forms.Application.SetSuspendState(Forms.PowerState.Hibernate, false, false)));
        Add(Dock.Right, "\uE708", "Uyku", () => Run(() => Forms.Application.SetSuspendState(Forms.PowerState.Suspend, false, false)));
        Add(Dock.Right, "\uE72E", "Kilitle", () => Run(() => LockWorkStation()));
        return new Border { Child = bar, Padding = new Thickness(18, 9, 16, 9), Background = ThemeService.Tone("#2E000000") };
    }

    // ---- Klavye ----

    /// <summary>Karolardayken yazılan harf doğrudan aramaya gider, Windows Başlat'taki gibi.</summary>
    private void TypeToSearch(object sender, TextCompositionEventArgs e)
    {
        if (_search.IsKeyboardFocused || e.Text.Length == 0 || char.IsControl(e.Text[0]) || e.Text == " ") return;
        _search.Focus();
        _search.Text += e.Text;
        _search.CaretIndex = _search.Text.Length;
        e.Handled = true;
    }

    [DllImport("powrprof.dll")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool IsPwrHibernateAllowed();
}

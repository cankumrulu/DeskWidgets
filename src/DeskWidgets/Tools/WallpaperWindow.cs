using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Docking;

namespace DeskWidgets.Tools;

/// <summary>Duvar kâğıdı galerisi: dosya ekle, tıklayıp uygula, oynatma ayarlarını seç.</summary>
public sealed class WallpaperWindow : Window
{
    private static WallpaperWindow? _open;

    private readonly WidgetManager _manager;
    private readonly WrapPanel _gallery = new();
    private readonly WrapPanel _options = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock _note = new() { FontSize = 11.5, Opacity = 0.65, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _convert;
    private readonly WrapPanel _filters = new();
    private readonly List<WallpaperSource> _library = new();
    private int _filter;
    private readonly TextBox _search = new() { Width = 140, Height = 32, Padding = new Thickness(8, 0, 8, 0), Style = (Style)Application.Current.FindResource("CardTextBox"), VerticalContentAlignment = VerticalAlignment.Center };

    public static void Open(WidgetManager manager)
    {
        if (_open is null)
        {
            _open = new WallpaperWindow(manager);
            _open.Show();
        }
        _open.WindowState = WindowState.Normal;
        _open.Activate();
    }

    private WallpaperWindow(WidgetManager manager)
    {
        _manager = manager;
        Title = L.T("DeskWidgets duvar kâğıdı");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Width = 600;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AllowDrop = true;
        // Liste uzayınca pencere aşağı doğru büyür; ekrandan taşmasın.
        SizeChanged += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            if (Top + ActualHeight > area.Bottom) Top = Math.Max(area.Top, area.Bottom - ActualHeight);
        };

        var head = new DockPanel();
        var close = DownloadWindow.Flat("\uE8BB", Close);
        close.FontFamily = (FontFamily)Application.Current.FindResource("IconFont");
        close.ToolTip = L.T("Kapat");
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = L.T("Duvar kâğıdı"), FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });

        var add = DownloadWindow.Flat("+ Resim ya da video ekle", Browse);
        add.SetResourceReference(BackgroundProperty, "Accent");
        var restore = DownloadWindow.Flat("Eski duvar kâğıdıma dön", () =>
        {
            if (Wallpaper.Restore(_manager)) Show(null);
        });
        var engine = DownloadWindow.Flat(ImportProject.Say("Wallpaper Engine’den içe aktar","Import from Wallpaper Engine"), AddEngine);
        engine.Margin = new Thickness(6, 0, 0, 0);
        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 8) };
        DockPanel.SetDock(restore, Dock.Right);
        actions.Children.Add(restore);
        var adding = new StackPanel { Orientation = Orientation.Horizontal };
        adding.Children.Add(add);
        adding.Children.Add(engine);
        actions.Children.Add(adding);

        var panel = new StackPanel { Width = 536 };
        panel.Children.Add(head);
        panel.Children.Add(actions);
        _filters.Margin = new Thickness(0, 0, 0, 8);
        _search.ToolTip = L.T("Başlıkta ara");
        _search.TextChanged += (_, _) => Render();
        panel.Children.Add(_filters);
        panel.Children.Add(new ScrollViewer { Content = _gallery, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        panel.Children.Add(_options);
        panel.Children.Add(_note);
        _convert = DownloadWindow.Flat("", () => _ = ConvertAsync());
        _convert.HorizontalAlignment = HorizontalAlignment.Left;
        _convert.Margin = new Thickness(0, 8, 0, 0);
        _convert.SetResourceReference(BackgroundProperty, "Accent");
        panel.Children.Add(_convert);
        Content = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Child = new ScrollViewer
            { Content = panel, MaxHeight = SystemParameters.WorkArea.Height - 65, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };

        Show(null);
        ShowOptions();
        Action<string> failed = Show;
        Wallpaper.Failed += failed;
        VideoConverter.Changed += ShowConvert;
        Closed += (_, _) =>
        {
            Wallpaper.Failed -= failed;
            VideoConverter.Changed -= ShowConvert;
            _open = null;
        };
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) Add(files);
        };
        MouseLeftButtonDown += (_, _) => DragMove();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    private void Browse()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = L.T("Duvar kâğıdı olacak dosyalar"),
            Multiselect = true,
            Filter = "Resim, video ve web|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.gif;*.webp;*.apng;*.avif;*.mp4;*.m4v;*.mov;*.mkv;*.webm;*.ogv;*.wmv;*.avi;*.html;*.htm;project.json",
        };
        if (dialog.ShowDialog(this) == true) Add(dialog.FileNames);
    }

    /// <summary>Dosyalar kopyalanmaz; listede yalnızca yolları tutulur. Tek dosya eklenince hemen uygulanır.</summary>
    private void Add(string[] files)
    {
        // Klasör bırakılırsa içindeki Wallpaper Engine projesi alınır.
        var usable = files.Select(f => Wallpaper.Resolve(f)?.Path).OfType<string>().ToList();
        var list = _manager.Settings.Wallpapers;
        foreach (var file in usable.Where(f => !list.Contains(f, StringComparer.OrdinalIgnoreCase))) list.Add(file);
        _manager.Save();
        if (usable.Count == 1 && !Wallpaper.Apply(_manager, usable[0])) return;
        Show(usable.Count == 0 ? "Bu dosya türü desteklenmiyor." : null);
    }

    private void AddEngine()
    {
        var dialog=new WallpaperImportWindow(this,_manager);
        dialog.ShowDialog();
        if(dialog.Imported==0) return;
        _filter=0;
        _search.Clear();
        Show(ImportProject.Say($"{dialog.Imported} duvar kâğıdı yerel kütüphanede.",$"{dialog.Imported} wallpapers in your local library."));
    }

    private void ShowConvert()
    {
        var running = VideoConverter.Source is not null;
        _convert.Visibility = running || Wallpaper.Unplayable is not null ? Visibility.Visible : Visibility.Collapsed;
        _convert.IsEnabled = !running;
        _convert.Content = running ? VideoConverter.Status
            : File.Exists(GifConverter.FfmpegPath) ? L.T("Videoyu dönüştür ve uygula")
            : L.T("Videoyu dönüştür ve uygula  (önce FFmpeg iner)");
    }

    private async Task ConvertAsync()
    {
        if (Wallpaper.Unplayable is not { } broken || Wallpaper.Resolve(broken) is not { } source) return;
        var made = await VideoConverter.RunAsync(source.File);
        if (made is null)
        {
            _open?.Show("Video dönüştürülemedi. Dosya bozuk, klasör yazmaya kapalı ya da internet yok olabilir.");
            return;
        }
        // Oynamayan kayıt listeden çıkar; dosyanın kendisine dokunulmaz.
        var list = _manager.Settings.Wallpapers;
        list.Remove(broken);
        list.Add(made);
        if (!Wallpaper.Apply(_manager, made)) return;
        _open?.Show($"{Path.GetFileName(made)} oluşturuldu ve uygulandı. Asıl dosya olduğu gibi duruyor.");
    }

    private void Show(string? note)
    {
        ShowConvert();
        _library.Clear();
        _library.AddRange(_manager.Settings.Wallpapers.Distinct(StringComparer.OrdinalIgnoreCase).Select(Wallpaper.Resolve).OfType<WallpaperSource>());
        ShowOptions();
        Filters();
        Render();
        _note.Text = note ?? (Wallpaper.Unplayable is { } broken ? L.F($"{Path.GetFileName(broken)} oynatılamadı: biçimi desteklenmiyor.")
            : _gallery.Children.Count == 0
            ? L.T("Resim, video ya da web sayfası ekle; buraya sürükleyip de bırakabilirsin.")
            : L.T("Tıkla: uygula. Sağ tık: listeden kaldır (dosya silinmez)."));
        if (Wallpaper.OtherAppRunning)
            _note.Text += L.T("\nWallpaper Engine ya da Lively açık: ikisi birden çalışıp işlemci harcar. Buradan yöneteceksen onu kapat.");
    }

    private static bool Mine(WallpaperSource source) => source.Personal || source.Path.Contains(@"\myprojects\", StringComparison.OrdinalIgnoreCase);

    private void Filters()
    {
        _filters.Children.Clear();
        string[] labels = [L.T("Tümü"), L.T("Projelerim"), "Video", "Web", L.T("Resim")];
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            var chip = DownloadWindow.Flat(labels[i], () => { _filter = index; Filters(); Render(); });
            chip.Margin = new Thickness(0, 0, 4, 2);
            if (i == _filter) chip.SetResourceReference(BackgroundProperty, "Accent");
            _filters.Children.Add(chip);
        }
        _filters.Children.Add(_search);
    }

    private void Render()
    {
        _gallery.Children.Clear();
        foreach (var s in _library.OrderByDescending(Mine))
        {
            if (!s.Title.Contains(_search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)) continue;
            if (_filter switch { 1 => Mine(s), 2 => s.Kind is WallpaperKind.Media or WallpaperKind.Legacy,
                3 => s.Kind == WallpaperKind.Web, 4 => s.Kind == WallpaperKind.Image, _ => true }) _gallery.Children.Add(Tile(s));
        }
        if (_gallery.Children.Count == 0 && _library.Count > 0)
            _gallery.Children.Add(new TextBlock { Text = L.T("Eşleşme yok"), Margin = new Thickness(8) });
    }

    private Button Tile(WallpaperSource source)
    {
        var path = source.Path;
        var picture = new Image { Width = 162, Height = 91, Stretch = Stretch.UniformToFill, ClipToBounds = true };
        // Küçük resimler pencere çizildikten sonra, tek tek okunur.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (picture.IsLoaded)
                picture.Source = ShellIcon.Thumbnail(source.Preview, 320);
        });
        var name = new TextBlock
        {
            Text = (source.Kind == WallpaperKind.Image ? "" : "▶  ") + source.Title,
            FontSize = 11, MaxWidth = 162, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0),
        };
        var content = new StackPanel();
        content.Children.Add(new Border { Width = 162, Height = 91, ClipToBounds = true, Background = ThemeService.Tone("#30000000"), Child = picture });
        content.Children.Add(name);
        string kind = source.Kind switch { WallpaperKind.Image => L.T("Resim"),
            WallpaperKind.Web => "Web", _ => Path.GetExtension(source.File).TrimStart('.').ToUpperInvariant() };
        content.Children.Add(new TextBlock { Text = kind, FontSize = 10.5, Opacity = .75, Margin = new Thickness(0, 2, 0, 2) });
        var tile = DownloadWindow.Flat("", () =>
        {
            if (Wallpaper.Apply(_manager, path)) Show(null);
        });
        tile.Content = content;
        tile.Padding = new Thickness(4);
        tile.Margin = new Thickness(0, 0, 3, 6);
        tile.ToolTip = source.Title + "\n" + path;
        if (string.Equals(path, _manager.Settings.Wallpaper, StringComparison.OrdinalIgnoreCase))
            tile.SetResourceReference(BackgroundProperty, "Accent");

        var remove = new MenuItem { Header = L.T("Listeden kaldır") };
        remove.Click += (_, _) =>
        {
            _manager.Settings.Wallpapers.Remove(path);
            _manager.Save();
            Show(null);
        };
        tile.ContextMenu = new ContextMenu();
        tile.ContextMenu.Items.Add(remove);
        return tile;
    }

    private void ShowOptions()
    {
        _options.Children.Clear();
        var settings = _manager.Settings;
        void Chip(string text, bool on, Action toggle)
        {
            var chip = DownloadWindow.Flat(text, () =>
            {
                toggle();
                _manager.Save();
                Wallpaper.Refresh();
                ShowOptions();
            });
            chip.Margin = new Thickness(0, 0, 6, 4);
            if (on) chip.SetResourceReference(BackgroundProperty, "Accent");
            _options.Children.Add(chip);
        }
        Chip(L.T("Video sesi"), !settings.WallpaperMuted, () => settings.WallpaperMuted = !settings.WallpaperMuted);
        Chip(L.T("Sığdır (kırpma)"), settings.WallpaperFit, () => settings.WallpaperFit = !settings.WallpaperFit);
        Chip(L.T("Pencere kaplayınca duraklat"), settings.WallpaperPauseCovered, () => settings.WallpaperPauseCovered = !settings.WallpaperPauseCovered);
        Chip(L.T("Pilde duraklat"), settings.WallpaperPauseBattery, () => settings.WallpaperPauseBattery = !settings.WallpaperPauseBattery);
    }
}

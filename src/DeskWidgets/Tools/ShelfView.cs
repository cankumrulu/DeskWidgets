using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeskWidgets.Core;
using DeskWidgets.Docking;

namespace DeskWidgets.Tools;

/// <summary>
/// Raf: dosyaları geçici olarak bırakıp başka yere sürüklemek, kopyalamak ya da taşımak için.
/// Raf yalnızca yol tutar; dosyalar bırakıldıkları yerde kalır ve raf temizlenince silinmez.
/// </summary>
public sealed class ShelfView : UserControl
{
    /// <summary>Raf dışarıdan değişince (ör. ekran görüntüsü rafa eklenince) açık görünümler yenilenir.</summary>
    private static event Action? Changed;

    private readonly AppSettings _settings;
    private readonly Action _save;
    private readonly ShelfTransferSession _transfer;
    private readonly WrapPanel _tiles = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = new() { FontSize = 11, Opacity = 0.7, Margin = new Thickness(2, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly WrapPanel _actions = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly StackPanel _transferPanel = new() { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
    private readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 100, Height = 4 };
    private readonly TextBlock _progressText = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 48, Margin = new Thickness(0, 4, 0, 4) };
    private readonly Button _cancel;
    private readonly Button _details;
    private bool _wasBusy;
    private Point _pressed;
    private string? _pressedPath;

    /// <summary>Rafa dışarıdan dosya eklemek için (ör. komut kutusu).</summary>
    public static void Add(WidgetManager manager, IEnumerable<string> paths)
    {
        AddTo(manager.Settings, paths);
        manager.Save();
        Changed?.Invoke();
    }

    /// <summary>Gömülü kullanımda (üst panel) kapat düğmesi yoktur.</summary>
    public event Action? CloseRequested;

    public ShelfView(AppSettings settings, Action save, bool showClose)
    {
        _settings = settings;
        _save = save;
        _transfer = ShelfTransferSession.For(settings);
        AllowDrop = true;
        Width = 520;

        var close = new Button { Content = "", Style = (Style)Application.Current.FindResource("IconButton"), Width = 28, Height = 28, FontSize = 12, ToolTip = L.T("Kapat") };
        close.Click += (_, _) => CloseRequested?.Invoke();
        close.Visibility = showClose ? Visibility.Visible : Visibility.Collapsed;

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(close, 1);
        header.Children.Add(_title);
        header.Children.Add(close);
        _actions.HorizontalAlignment = HorizontalAlignment.Left;
        _actions.Margin = new Thickness(0, 10, 0, 0);

        var scroll = new ScrollViewer { Content = _tiles, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var panel = new StackPanel();
        panel.Children.Add(header);
        panel.Children.Add(_actions);
        panel.Children.Add(scroll);
        _progress.Style = (Style)Application.Current.FindResource("SlimProgress");
        _transferPanel.Children.Add(_progress);
        _transferPanel.Children.Add(_progressText);
        _cancel = ActionButton("", L.T("İptal"), L.T("Süren aktarımı durdur"), _transfer.Cancel);
        _cancel.HorizontalAlignment = HorizontalAlignment.Right;
        _transferPanel.Children.Add(_cancel);
        panel.Children.Add(_transferPanel);
        panel.Children.Add(_status);
        _details = ActionButton("", L.T("Ayrıntılar"), L.T("Aktarılamayan öğeleri göster"), ShowTransferDetails);
        _details.Visibility = Visibility.Collapsed;
        panel.Children.Add(_details);
        Content = panel;

        DragOver += (_, e) =>
        {
            e.Effects = !_transfer.Busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            if (_transfer.Busy) { e.Handled = true; return; }
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
            AddTo(_settings, paths);
            _save();
            Refresh();
            _status.Text = L.F($"{paths.Length} öğe rafa eklendi.");
        };
        Loaded += (_, _) =>
        {
            Changed += Refresh;
            _transfer.Changed += TransferChanged;
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            Changed -= Refresh;
            _transfer.Changed -= TransferChanged;
        };
        Refresh();
    }

    private static void AddTo(AppSettings settings, IEnumerable<string> paths)
    {
        foreach (var path in paths)
            if ((File.Exists(path) || Directory.Exists(path)) && !settings.Shelf.Contains(path, StringComparer.OrdinalIgnoreCase))
                settings.Shelf.Add(path);
    }

    private void Refresh()
    {
        // Başka yerde silinen ya da taşınan dosyalar raftan düşer.
        if (_settings.Shelf.RemoveAll(p => !File.Exists(p) && !Directory.Exists(p)) > 0) _save();

        var items = _settings.Shelf;
        _title.Text = items.Count == 0 ? L.T("Raf") : L.F($"Raf  ·  {items.Count} öğe");
        _tiles.Children.Clear();
        _actions.Children.Clear();
        _actions.IsEnabled = !_transfer.Busy;
        _tiles.IsEnabled = !_transfer.Busy;
        _actions.Opacity = _transfer.Busy ? .5 : 1;
        _tiles.Opacity = _transfer.Busy ? .6 : 1;
        _wasBusy = _transfer.Busy;
        UpdateTransfer();

        if (items.Count == 0)
        {
            _tiles.Children.Add(new TextBlock
            {
                Text = L.T("Dosyaları buraya bırak. Dosyalar yerinde kalır; raf yalnızca yolunu tutar."),
                Opacity = 0.6, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 14, 4, 14), MaxWidth = 500,
            });
            return;
        }

        _actions.Children.Add(ActionButton("", L.T("Kopyala…"), L.T("Hepsini bir klasöre kopyala"), () => Transfer(move: false)));
        _actions.Children.Add(ActionButton("", L.T("Taşı…"), L.T("Hepsini bir klasöre taşı"), () => Transfer(move: true)));
        _actions.Children.Add(DragAllChip());
        var images = items.Where(FileConverter.IsImage).ToList();
        if (images.Count > 0)
        {
            var convert = ActionButton("\uE91B", L.T("Resimleri dönüştür"), L.F($"Raftaki {images.Count} resim için: çevir, küçült, PDF yap (yeni dosya olur)"), () => { });
            convert.Click += (_, _) =>
            {
                var menu = ConvertMenu(images);
                menu.PlacementTarget = convert;
                menu.IsOpen = true;
            };
            _actions.Children.Add(convert);
        }
        if (items.Count > 0)
            _actions.Children.Add(ActionButton("\uE8B7", L.T("ZIP yap"), L.T("Raftaki her şeyi tek ZIP dosyası yapar (kaynaklar yerinde kalır)"),
                async () => AddResults(await MediaConverter.ConvertWithToastAsync(items.ToList(), "zip"))));
        var documents = items.Where(OfficeConverter.IsDocument).ToList();
        if (documents.Count > 0)
            _actions.Children.Add(ActionButton("\uE8A5", L.T("Belgeleri PDF yap"), L.F($"Raftaki {documents.Count} belge Office ile PDF olur (yeni dosya)"),
                async () => AddResults(await OfficeConverter.ConvertWithToastAsync(documents))));
        var pdfs = items.Where(PdfTools.IsPdf).ToList();
        if (pdfs.Count > 1)
            _actions.Children.Add(ActionButton("\uE8A5", L.T("PDF'leri birleştir"), L.F($"Raftaki {pdfs.Count} PDF raftaki sırayla tek dosya olur"),
                async () => AddResults(await PdfTools.MergeWithToastAsync(pdfs))));
        _actions.Children.Add(ActionButton("", L.T("Temizle"), L.T("Rafı boşalt (dosyalar silinmez)"), Clear));

        foreach (var path in items.ToList()) _tiles.Children.Add(Tile(path));
    }

    private FrameworkElement Tile(string path)
    {
        var name = new TextBlock
        {
            Text = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path,
            FontSize = 11, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxHeight = 30, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var stack = new StackPanel { Width = 84, Background = Brushes.Transparent, ToolTip = path };
        stack.Children.Add(new Image { Source = ShellIcon.Fit(ShellIcon.Get(path), 40), Width = 40, Height = 40, Margin = new Thickness(0, 6, 0, 4) });
        stack.Children.Add(name);

        var remove = new Button
        {
            Content = "", Style = (Style)Application.Current.FindResource("IconButton"), Width = 20, Height = 20, FontSize = 9,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, ToolTip = L.T("Raftan çıkar"),
            Visibility = Visibility.Hidden,
        };
        remove.Click += (_, _) =>
        {
            _settings.Shelf.Remove(path);
            _save();
            Refresh();
        };

        if (FileConverter.IsImage(path)) stack.ContextMenu = ConvertMenu(new[] { path });
        else if (OfficeConverter.IsDocument(path)) stack.ContextMenu = OfficeMenu(path, "PDF yap");
        else if (GifConverter.IsVideo(path))
        {
            stack.ContextMenu = GifMenu(path);
            stack.ContextMenu.Items.Add(MediaItem(path, "mp3", "Sesini MP3 yap"));
            stack.ContextMenu.Items.Add(MediaItem(path, "mp4", "MP4'e çevir"));
        }
        else if (MediaConverter.IsAudio(path))
        {
            stack.ContextMenu = new ContextMenu();
            foreach (var format in new[] { "mp3", "m4a", "wav" })
                if (!path.EndsWith("." + format, StringComparison.OrdinalIgnoreCase))
                    stack.ContextMenu.Items.Add(MediaItem(path, format, format.ToUpperInvariant() + " yap"));
        }
        else if (PdfTools.IsPdf(path))
        {
            stack.ContextMenu = PdfMenu(path);
            stack.ContextMenu.Items.Add(OfficeItem(path, "Word'e çevir"));
        }
        if (File.Exists(path) || Directory.Exists(path))
        {
            var send = new MenuItem { Header = L.T("Telefona gönder (QR)") };
            send.Click += (_, _) => PhoneShare.ShowFor(path);
            (stack.ContextMenu ??= new ContextMenu()).Items.Add(send);
        }
        var tile = new Grid { Margin = new Thickness(2) };
        tile.Children.Add(stack);
        tile.Children.Add(remove);
        var border = new Border { CornerRadius = new CornerRadius(10), Child = tile, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        border.MouseEnter += (_, _) =>
        {
            remove.Visibility = Visibility.Visible;
            border.Background = (Brush)Application.Current.FindResource("SubtleFill");
        };
        border.MouseLeave += (_, _) =>
        {
            remove.Visibility = Visibility.Hidden;
            border.Background = Brushes.Transparent;
        };
        border.MouseLeftButtonDown += (_, e) =>
        {
            _pressed = e.GetPosition(this);
            _pressedPath = path;
            e.Handled = true; // Pencereyi taşıma.
        };
        border.MouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _pressedPath != path || !PassedDragThreshold(e.GetPosition(this))) return;
            _pressedPath = null;
            DragOut(new[] { path });
        };
        border.MouseLeftButtonUp += (_, _) => _pressedPath = null;
        border.MouseLeftButtonUp += (_, e) =>
        {
            if (e.ClickCount == 2) OpenItem(path);
        };
        border.MouseDown += (_, e) =>
        {
            if (e.ClickCount == 2) OpenItem(path);
        };
        return border;
    }

    private MenuItem MediaItem(string path, string format, string header)
    {
        var item = new MenuItem { Header = L.T(header) };
        item.Click += async (_, _) => AddResults(await MediaConverter.ConvertWithToastAsync(new[] { path }, format));
        return item;
    }

    private MenuItem OfficeItem(string path, string header)
    {
        var item = new MenuItem { Header = L.T(header) };
        item.Click += async (_, _) => AddResults(await OfficeConverter.ConvertWithToastAsync(new[] { path }));
        return item;
    }

    private ContextMenu OfficeMenu(string path, string header) => new() { Items = { OfficeItem(path, header) } };

    private ContextMenu GifMenu(string video)
    {
        var menu = new ContextMenu();
        var item = new MenuItem { Header = L.F($"GIF yap (ilk {GifConverter.Seconds} saniye)") };
        item.Click += async (_, _) => AddResults(await GifConverter.ConvertWithToastAsync(new[] { video }));
        menu.Items.Add(item);
        return menu;
    }

    private ContextMenu PdfMenu(string pdf)
    {
        var menu = new ContextMenu();
        var split = new MenuItem { Header = L.T("Sayfalara böl") };
        split.Click += async (_, _) => AddResults(await PdfTools.SplitWithToastAsync(pdf));
        menu.Items.Add(split);
        var merge = new MenuItem { Header = L.T("Raftaki PDF'leri birleştir") };
        merge.Click += async (_, _) => AddResults(await PdfTools.MergeWithToastAsync(_settings.Shelf.Where(PdfTools.IsPdf).ToList()));
        menu.Items.Add(merge);
        menu.Opened += (_, _) => merge.IsEnabled = _settings.Shelf.Count(PdfTools.IsPdf) > 1;
        return menu;
    }

    private void AddResults(List<string> made)
    {
        if (made.Count == 0) return;
        AddTo(_settings, made);
        _save();
        Refresh();
    }

    /// <summary>Resim dönüştürme menüsü. Çıktılar kaynağın yanında yeni dosya olur ve rafa eklenir; hiçbir şeyin üzerine yazılmaz.</summary>
    private ContextMenu ConvertMenu(IReadOnlyList<string> images)
    {
        var menu = new ContextMenu();
        void Add(string header, Func<List<string>> work, ItemsControl? into = null)
        {
            var item = new MenuItem { Header = header };
            item.Click += async (_, _) =>
            {
                var made = await Task.Run(work);
                if (made.Count == 0)
                {
                    ToastWindow.Show(L.T("Dönüştürülemedi"), L.T("Resim okunamadı ya da yeni dosya yazılamadı."));
                    return;
                }
                AddTo(_settings, made);
                _save();
                Refresh();
                ToastWindow.Show(L.T("Dönüştürüldü"), made.Count == 1 ? L.F($"{Path.GetFileName(made[0])} oluşturuldu (kaynak değişmedi).") : L.F($"{made.Count} yeni dosya oluşturuldu, rafa eklendi."));
            };
            (into ?? menu).Items.Add(item);
        }
        // Kalite menü açıkken değiştirilebildiği için tıklandığı an okunur.
        List<string> Each(ImageKind kind, int maxSide) => images.Select(p => FileConverter.ConvertImage(p, kind, maxSide, _settings.ConvertQuality)).OfType<string>().ToList();
        Add("PNG'ye çevir", () => Each(ImageKind.Png, 0));
        Add("JPG'ye çevir", () => Each(ImageKind.Jpg, 0));
        var shrink = new MenuItem { Header = L.T("Küçült (JPG)") };
        foreach (var side in new[] { 3840, 1920, 1280, 640 })
            Add($"Uzun kenar en çok {side} px", () => Each(ImageKind.Jpg, side), shrink);
        menu.Items.Add(shrink);
        menu.Items.Add(new Separator());
        Add(images.Count > 1 ? "Hepsini tek PDF yap" : "PDF yap", () => FileConverter.ToPdf(images, quality: _settings.ConvertQuality) is { } pdf ? new List<string> { pdf } : new List<string>());

        var quality = new MenuItem { Header = L.T("JPG kalitesi") };
        foreach (var (label, value) in new[] { ("En yüksek (büyük dosya)", 97), ("Normal", 90), ("Küçük dosya", 75) })
        {
            var choice = new MenuItem { Header = label, IsCheckable = true, IsChecked = _settings.ConvertQuality == value, StaysOpenOnClick = true };
            choice.Click += (_, _) =>
            {
                _settings.ConvertQuality = value;
                _save();
                foreach (MenuItem other in quality.Items) other.IsChecked = other == choice;
            };
            quality.Items.Add(choice);
        }
        menu.Items.Add(quality);
        // Raf karolarının menüsü önceden kurulur: açılırken güncel seçim gösterilir.
        menu.Opened += (_, _) =>
        {
            int i = 0;
            foreach (MenuItem choice in quality.Items) choice.IsChecked = _settings.ConvertQuality == new[] { 97, 90, 75 }[i++];
        };
        return menu;
    }

    private bool PassedDragThreshold(Point now) =>
        Math.Abs(now.X - _pressed.X) > SystemParameters.MinimumHorizontalDragDistance ||
        Math.Abs(now.Y - _pressed.Y) > SystemParameters.MinimumVerticalDragDistance;

    private static void OpenItem(string path)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Logger.Error($"Raftan açılamadı: {path}", ex);
        }
    }

    private void DragOut(string[] paths)
    {
        var data = new DataObject(DataFormats.FileDrop, paths);
        var effect = DragDrop.DoDragDrop(this, data, DragDropEffects.Copy | DragDropEffects.Move);
        // Taşındıysa dosya artık orada değil; raftan düşer.
        if (effect == DragDropEffects.Move) Refresh();
    }

    private Button ActionButton(string glyph, string text, string tip, Action run)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var button = new Button { Content = content, ToolTip = tip, Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(0, 0, 6, 0) };
        button.Click += (_, _) => run();
        return button;
    }

    /// <summary>Tutulup bir yere bırakıldığında rafın tamamını taşıyan düğme.</summary>
    private FrameworkElement DragAllChip()
    {
        var chip = ActionButton("", L.T("Hepsini sürükle"), L.T("Basılı tutup bir klasöre ya da uygulamaya bırak"), () => { });
        chip.Cursor = Cursors.SizeAll;
        chip.PreviewMouseLeftButtonDown += (_, e) => _pressed = e.GetPosition(this);
        chip.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || !PassedDragThreshold(e.GetPosition(this))) return;
            DragOut(_settings.Shelf.ToArray());
        };
        return chip;
    }

    private void Clear()
    {
        _settings.Shelf.Clear();
        _save();
        Refresh();
        _status.Text = L.T("Raf boşaltıldı. Dosyalara dokunulmadı.");
    }

    private async void Transfer(bool move)
    {
        if (_transfer.Busy) return;
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = move ? L.T("Rafı nereye taşıyayım?") : L.T("Rafı nereye kopyalayayım?") };
        if (PopupGuard.Hold(() => dialog.ShowDialog(Window.GetWindow(this))) != true) return;

        await _transfer.StartAsync(_settings, _save, dialog.FolderName, move);
    }

    private void TransferChanged()
    {
        if (_wasBusy != _transfer.Busy) Refresh();
        else UpdateTransfer();
    }

    private void ShowTransferDetails()
    {
        var text = new TextBox
        {
            Text = string.Join("\n\n", _transfer.Errors), IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Style = (Style)Application.Current.FindResource("CardTextBox")
        };
        PopupGuard.Hold(() => Dialogs.Create(Window.GetWindow(this), L.T("Aktarım ayrıntıları"),
            L.F($"{_transfer.Errors.Count} hata kaydı"), text, "Tamam", null, defaultIsCancel: false).ShowDialog());
    }

    private void UpdateTransfer()
    {
        _transferPanel.Visibility = _transfer.Busy ? Visibility.Visible : Visibility.Collapsed;
        _details.Visibility = !_transfer.Busy && _transfer.Errors.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _cancel.IsEnabled = !_transfer.Cancelling;
        _cancel.ToolTip = L.T("Tamamlananlar hedefte kalır; yarım kalan dosya temizlenir.");
        if (!_transfer.Busy)
        {
            if (_transfer.Message.Length > 0) _status.Text = _transfer.Message;
            return;
        }
        var progress = _transfer.Progress;
        _progress.IsIndeterminate = progress?.Preparing == true;
        _progress.Value = progress?.Percent ?? 0;
        _progressText.ToolTip = progress?.Current;
        _progressText.Text = progress?.Preparing == true
            ? (progress.Current.Length == 0 ? L.T("Dosyalar hazırlanıyor…") : L.F($"Hazırlanıyor · {progress.Current}")) :
            L.F($"%{progress?.Percent:0} · {progress?.Processed}/{progress?.Total} öğe · {progress?.Current}");
        if (progress?.Remaining is { } remaining)
            _progressText.Text += L.T(" · yaklaşık ") + Remaining(remaining);
        _status.Text = _transfer.Cancelling ? L.T("Durduruluyor… Tamamlanan aktarımlar korunuyor.") :
            L.T("Bu pencereyi kapatıp açabilirsin; aktarım devam eder.");
    }

    private static string Remaining(TimeSpan time) => time.TotalMinutes < 1
        ? L.F($"{Math.Max(1, (int)time.TotalSeconds)} sn kaldı")
        : time.TotalHours < 1 ? L.F($"{(int)time.TotalMinutes} dk {time.Seconds} sn kaldı")
        : L.F($"{(int)time.TotalHours} sa {time.Minutes} dk kaldı");
}

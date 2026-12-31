using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>İndirici penceresi: bağlantıyı yapıştır, biçimi seç, indir.</summary>
public sealed class DownloadWindow : Window
{
    private static DownloadWindow? _open;
    private static readonly (string Label, DownloadFormat Format)[] Formats =
    {
        ("En iyi", DownloadFormat.Best), ("4K", DownloadFormat.P2160), ("1440p", DownloadFormat.P1440), ("1080p", DownloadFormat.P1080),
        ("720p", DownloadFormat.P720), ("480p", DownloadFormat.P480), ("MP3", DownloadFormat.Mp3), ("M4A", DownloadFormat.M4a),
    };

    /// <summary>Zemini ve hizayı düğmenin kendisinden alan düz düğme.</summary>
    private static readonly Style FlatStyle = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
            <Setter Property="Foreground" Value="{DynamicResource TextPrimary}" />
            <Setter Property="Background" Value="{DynamicResource Ink1F}" />
            <Setter Property="Cursor" Value="Hand" />
            <Setter Property="Focusable" Value="False" />
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <Border x:Name="Bd" Background="{TemplateBinding Background}" CornerRadius="7" Padding="{TemplateBinding Padding}">
                            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" />
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Bd" Property="Opacity" Value="0.8" /></Trigger>
                            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Bd" Property="Opacity" Value="0.45" /></Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
        """);

    private readonly WidgetManager _manager;
    private readonly TextBox _url;
    private readonly WrapPanel _formats = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly TextBlock _folder = new() { FontSize = 12, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _note = new() { FontSize = 11.5, Opacity = 0.65, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly Button _start;
    private readonly StackPanel _jobs = new();
    private readonly List<(DownloadJob Job, Action Handler)> _watched = new();

    public static void Open(WidgetManager manager, string? url = null)
    {
        if (_open is null)
        {
            _open = new DownloadWindow(manager);
            _open.Show();
        }
        if (url is null && Clipboard.ContainsText() && Downloader.IsWebUrl(Clipboard.GetText())) url = Clipboard.GetText().Trim();
        if (url is not null) _open._url.Text = url;
        _open.WindowState = WindowState.Normal;
        _open.Activate();
        _open._url.Focus();
        _open._url.SelectAll();
    }

    private DownloadWindow(WidgetManager manager)
    {
        _manager = manager;
        Title = L.T("DeskWidgets İndirici");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Width = 580;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var head = new DockPanel();
        var close = Flat("\uE8BB", Close);
        close.FontFamily = (FontFamily)Application.Current.FindResource("IconFont");
        close.ToolTip = L.T("Kapat");
        DockPanel.SetDock(close, Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock { Text = L.T("İndirici"), FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });

        _url = new TextBox { Style = (Style)Application.Current.FindResource("CardTextBox"), FontSize = 13.5, MaxLength = 2000, Height = 38, Padding = new Thickness(10, 0, 10, 0) };
        _url.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) _ = StartAsync();
        };

        var placeholder = new TextBlock { Text = L.T("Video ya da ses bağlantısını yapıştır"), Opacity = 0.45, FontSize = 13, Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        _url.TextChanged += (_, _) => placeholder.Visibility = _url.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var input = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        input.Children.Add(_url);
        input.Children.Add(placeholder);

        var folderRow = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var change = Flat(L.T("Klasörü değiştir"), ChooseFolder);
        DockPanel.SetDock(change, Dock.Right);
        folderRow.Children.Add(change);
        folderRow.Children.Add(_folder);

        _start = Flat("", () => _ = StartAsync());
        _start.Margin = new Thickness(0, 8, 0, 0);
        _start.Height = 36;
        _start.SetResourceReference(BackgroundProperty, "Accent");
        _start.SetResourceReference(ForegroundProperty, "OnAccent");

        var update = Flat(L.T("yt-dlp'yi güncelle"), () => _ = UpdateAsync());
        update.Opacity = 0.7;
        var extension = Flat(L.T("Eklenti kur (isteğe bağlı)"), InstallExtension);
        extension.Opacity = 0.7;
        var bottom = new DockPanel();
        DockPanel.SetDock(update, Dock.Right);
        bottom.Children.Add(update);
        extension.HorizontalAlignment = HorizontalAlignment.Left;
        bottom.Children.Add(extension);

        var panel = new StackPanel { Width = 516 };
        panel.Children.Add(head);
        panel.Children.Add(input);
        panel.Children.Add(_formats);
        panel.Children.Add(folderRow);
        panel.Children.Add(_start);
        panel.Children.Add(_note);
        panel.Children.Add(new ScrollViewer { Content = _jobs, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 8, 0, 0) });
        panel.Children.Add(bottom);
        var card = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Child = panel };
        Content = card;

        ShowFormats();
        ShowState();
        foreach (var job in Downloader.Jobs) AddRow(job);
        void OnAdded(DownloadJob job) => AddRow(job, top: true);
        Downloader.Added += OnAdded;
        Closed += (_, _) => Downloader.Added -= OnAdded;

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is not TextBox) DragMove();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Closed += (_, _) =>
        {
            foreach (var (job, handler) in _watched) job.Changed -= handler;
            _open = null;
        };
    }

    internal static Button Flat(string text, Action click)
    {
        var button = new Button { Content = text, Style = FlatStyle, Padding = new Thickness(10, 4, 10, 4), FontSize = 12.5 };
        button.Click += (_, _) => click();
        return button;
    }

    private string Folder => _manager.Settings.DownloadFolder is { Length: > 0 } chosen
        ? chosen
        : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    private void InstallExtension()
    {
        try
        {
            BrowserBridge.Install();
            Clipboard.SetText(BrowserBridge.ExtensionFolder);
            _note.Text = L.T("Hazır. Tarayıcında chrome://extensions (Opera'da opera://extensions, Edge'de edge://extensions) sayfasını aç, ") +
                         L.T("\"Geliştirici modu\"nu aç, \"Paketlenmemiş öğe yükle\"ye tıkla ve şu klasörü seç (yolu panoya kopyalandı):\n") + BrowserBridge.ExtensionFolder;
        }
        catch (Exception ex)
        {
            Logger.Error("Tarayıcı eklentisi kurulamadı", ex);
            _note.Text = L.T("Eklenti hazırlanamadı: ") + ex.Message;
        }
    }

    private void ShowFormats()
    {
        _formats.Children.Clear();
        foreach (var (label, format) in Formats)
        {
            int value = (int)format;
            var chip = Flat(label, () =>
            {
                _manager.Settings.DownloadFormat = value;
                _manager.Save();
                ShowFormats();
            });
            chip.Margin = new Thickness(0, 0, 6, 4);
            if (value == _manager.Settings.DownloadFormat)
            {
                chip.SetResourceReference(BackgroundProperty, "Accent");
                chip.SetResourceReference(ForegroundProperty, "OnAccent");
            }
            _formats.Children.Add(chip);
        }
        var subtitles = Flat(L.T("Altyazı (TR/EN)"), () =>
        {
            _manager.Settings.DownloadSubtitles = !_manager.Settings.DownloadSubtitles;
            _manager.Save();
            ShowFormats();
        });
        subtitles.Margin = new Thickness(0, 0, 6, 4);
        subtitles.ToolTip = L.T("Varsa altyazıyı videoya gömer ve yanına .srt olarak da kaydeder");
        subtitles.IsEnabled = (DownloadFormat)_manager.Settings.DownloadFormat is not (DownloadFormat.Mp3 or DownloadFormat.M4a);
        if (_manager.Settings.DownloadSubtitles)
        {
            subtitles.SetResourceReference(BackgroundProperty, "Accent");
            subtitles.SetResourceReference(ForegroundProperty, "OnAccent");
        }
        _formats.Children.Add(subtitles);
    }

    private void ShowState()
    {
        _folder.Text = L.T("Kaydedilecek yer: ") + Folder;
        _start.Content = Downloader.ToolsReady ? L.T("İndir") : L.T("Araçları kur ve indir");
        _note.Text = Downloader.ToolsReady
            ? L.T("Yalnızca indirme hakkın olan içerikleri indir. DRM korumalı yayınlar (Netflix, Spotify…) indirilemez.")
            : L.T("İlk kullanımda yt-dlp, FFmpeg ve Deno resmi GitHub sürümlerinden indirilir (yaklaşık 250 MB, bir kez).");
    }

    private void ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = L.T("İndirilenlerin kaydedileceği klasör"), InitialDirectory = Folder };
        if (dialog.ShowDialog(this) != true) return;
        _manager.Settings.DownloadFolder = dialog.FolderName;
        _manager.Save();
        ShowState();
    }

    private async Task StartAsync()
    {
        var url = _url.Text.Trim();
        if (!_start.IsEnabled) return;
        if (!Downloader.IsWebUrl(url))
        {
            _note.Text = L.T("Geçerli bir bağlantı yapıştır (http ya da https ile başlayan).");
            return;
        }
        if (VideoLinks.IsIncompleteVideoAddress(url))
        {
            _note.Text = L.T("Tam video bağlantısı gerekli. Ana sayfa yerine videonun kendi bağlantısını kullan.");
            return;
        }
        var format = (DownloadFormat)Math.Clamp(_manager.Settings.DownloadFormat, 0, (int)DownloadFormat.P1440);
        if (!Downloader.ToolsReady)
        {
            _start.IsEnabled = false;
            try
            {
                var progress = new Progress<(string Text, double Percent)>(p => _note.Text = L.F($"{p.Text}  %{p.Percent:0}"));
                await Downloader.InstallAsync(progress, CancellationToken.None);
            }
            catch (Exception ex)
            {
                Logger.Error("İndirme araçları kurulamadı", ex);
                _note.Text = L.T("Araçlar kurulamadı: ") + ex.Message;
                return;
            }
            finally
            {
                _start.IsEnabled = true;
            }
            ShowState();
        }

        var job = new DownloadJob { Url = url, Format = format, Folder = Folder, Title = url, Subtitles = _manager.Settings.DownloadSubtitles };
        if (Downloader.FindActive(job) is not null)
        {
            job.Cancel.Dispose();
            _note.Text = L.T("Bu indirme zaten devam ediyor. İndirici penceresinden takip edebilirsin.");
            return;
        }
        _url.Clear();
        await Downloader.StartAsync(job);
    }

    private void AddRow(DownloadJob job, bool top = false)
    {
        var title = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
        var status = new TextBlock { FontSize = 11.5, Opacity = 0.65, TextWrapping = TextWrapping.Wrap, MaxHeight = 48 };
        var bar = new ProgressBar { Style = (Style)Application.Current.FindResource("SlimProgress"), Height = 4, Maximum = 100, Margin = new Thickness(0, 5, 0, 3) };
        var action = Flat("", () =>
        {
            if (!job.Finished) job.Cancel.Cancel();
            else if (job.File is { } file && System.IO.File.Exists(file)) Process.Start("explorer.exe", $"/select,\"{file}\"");
            else
            {
                _url.Text = job.Url;
                _url.Focus();
                _url.SelectAll();
                _note.Text = L.T("Bağlantıyı düzelt veya videodan yeniden kopyala, ardından İndir'e bas.");
            }
        });
        DockPanel.SetDock(action, Dock.Right);
        var text = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        text.Children.Add(title);
        text.Children.Add(bar);
        text.Children.Add(status);
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 2) };
        row.Children.Add(action);
        row.Children.Add(text);

        void Show()
        {
            title.Text = job.Title;
            status.Text = job.Status;
            bar.Value = job.Percent;
            bar.Visibility = job.Finished ? Visibility.Collapsed : Visibility.Visible;
            action.Content = !job.Finished ? L.T("İptal") : job.Failed ? L.T("Bağlantıyı düzenle") : L.T("Klasörde göster");
        }
        // İlerleme başka iş parçacığından gelir.
        void Handler() => Dispatcher.BeginInvoke(Show);
        job.Changed += Handler;
        _watched.Add((job, Handler));
        Show();
        if (top) _jobs.Children.Insert(0, row);
        else _jobs.Children.Add(row);
    }

    private async Task UpdateAsync()
    {
        if (!Downloader.ToolsReady || Downloader.Jobs.Any(j => !j.Finished))
        {
            _note.Text = Downloader.ToolsReady ? L.T("İndirme sürerken güncellenemez.") : L.T("Araçlar henüz kurulmadı.");
            return;
        }
        _note.Text = L.T("Güncelleme denetleniyor…");
        try
        {
            _note.Text = await Downloader.UpdateAsync();
        }
        catch (Exception ex)
        {
            Logger.Error("yt-dlp güncellenemedi", ex);
            _note.Text = L.T("Güncellenemedi: ") + ex.Message;
        }
    }
}

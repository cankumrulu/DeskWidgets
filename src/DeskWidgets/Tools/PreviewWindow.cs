using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskWidgets.Core;
using DeskWidgets.Docking;

namespace DeskWidgets.Tools;

/// <summary>
/// Dosya önizleme (Space): resimler, metin dosyaları, klasör içeriği; diğer her şey için Windows'un küçük resmi
/// (PDF'in ilk sayfası, video karesi, belge görünümü). Ok tuşları aynı klasördeki sonraki/önceki öğeye geçer.
/// Başka bir yere tıklanınca ya da Space/Esc ile kapanır; dosyaya hiçbir şey yapmaz.
/// </summary>
public sealed class PreviewWindow : Window
{
    private static readonly HashSet<string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".ico" };
    private static readonly HashSet<string> TextTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".log", ".json", ".xml", ".csv", ".tsv", ".ini", ".cfg", ".conf", ".yaml", ".yml", ".toml", ".bat", ".cmd", ".ps1",
        ".cs", ".csproj", ".xaml", ".py", ".js", ".ts", ".tsx", ".jsx", ".html", ".htm", ".css", ".java", ".kt", ".c", ".h", ".cpp", ".hpp",
        ".rs", ".go", ".sql", ".sh", ".php", ".rb", ".lua", ".gitignore", ".sln", ".srt", ".lrc",
    };
    private const int MaxTextBytes = 64 * 1024;
    private const int MaxFolderRows = 200;

    private static PreviewWindow? _open;

    private readonly IntPtr _previous;
    private readonly List<string> _siblings;
    private readonly Border _body = new() { MinWidth = 480, MinHeight = 220, MaxWidth = 860, MaxHeight = 540, CornerRadius = new CornerRadius(10), ClipToBounds = true };
    private readonly Image _icon = new() { Width = 36, Height = 36, Margin = new Thickness(0, 0, 12, 0) };
    private readonly TextBlock _name = new() { FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _meta = new() { FontSize = 11.5, Opacity = 0.65, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _counter = new() { FontSize = 11.5, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    private int _index;
    private int _version;
    private bool _closing;

    /// <summary>Seçili dosyalardan ilkini gösterir; açıksa yenisiyle değiştirir.</summary>
    public static void Open(IntPtr previousWindow, IReadOnlyList<string> selected)
    {
        _open?.Dismiss();
        if (selected.Count == 0) return;
        _open = new PreviewWindow(previousWindow, selected[0]);
        _open.Show();
        _open.Activate();
        _open.Focus();
    }

    private PreviewWindow(IntPtr previous, string path)
    {
        _previous = previous;
        _siblings = Siblings(path);
        _index = Math.Max(0, _siblings.FindIndex(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)));
        if (_siblings.Count == 0) _siblings.Add(path);

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Title = L.T("DeskWidgets önizleme");

        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(_name);
        titles.Children.Add(_meta);
        var close = new Button { Content = "", ToolTip = L.T("Kapat (Esc)"), Width = 28, Height = 28, FontSize = 12, Style = (Style)Application.Current.FindResource("IconButton") };
        close.Click += (_, _) => Dismiss();

        var phone = new Button { Content = "\uE8EA", ToolTip = L.T("Telefona gönder (QR)"), Width = 28, Height = 28, FontSize = 13, Style = (Style)Application.Current.FindResource("IconButton") };
        phone.Click += (_, _) => { var shown = _siblings[_index]; Dismiss(); PhoneShare.ShowFor(shown); };

        var header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(titles, 1);
        Grid.SetColumn(_counter, 2);
        Grid.SetColumn(phone, 3);
        Grid.SetColumn(close, 4);
        header.Children.Add(_icon);
        header.Children.Add(titles);
        header.Children.Add(_counter);
        header.Children.Add(phone);
        header.Children.Add(close);

        var hint = new TextBlock
        {
            Text = L.T("Space / Esc: kapat   ·   ← →: önceki / sonraki   ·   Enter: aç"),
            FontSize = 11, Opacity = 0.5, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
        };
        var column = new StackPanel { MaxWidth = 880 };
        column.Children.Add(header);
        column.Children.Add(_body);
        column.Children.Add(hint);
        Content = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Child = column };

        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => Dismiss();
        SizeChanged += (_, _) => Center();
        Closed += (_, _) =>
        {
            if (_open == this) _open = null;
            RestoreFocus();
        };
        _ = Show(_index);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Space or Key.Escape:
                Dismiss();
                break;
            case Key.Right or Key.Down:
                _ = Show(_index + 1);
                break;
            case Key.Left or Key.Up:
                _ = Show(_index - 1);
                break;
            case Key.Enter:
                OpenCurrent();
                Dismiss();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void Center()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Top + Math.Max(24, (area.Height - ActualHeight) / 2 - 20);
    }

    private async Task Show(int index)
    {
        if (index < 0 || index >= _siblings.Count) return;
        _index = index;
        int version = ++_version;
        var path = _siblings[index];

        _name.Text = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path;
        _meta.Text = "";
        _counter.Text = _siblings.Count > 1 ? L.F($"{index + 1} / {_siblings.Count}") : "";
        _icon.Source = ShellIcon.Get(path);
        _body.Child = Message(L.T("Yükleniyor…"));

        Data data;
        try
        {
            data = await Task.Run(() => Prepare(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or COMException)
        {
            Logger.Error($"Önizleme hazırlanamadı: {path}", ex);
            data = new Data { Notice = "Bu öğe önizlenemedi." };
        }
        if (version != _version || _closing) return; // Bu arada başka dosyaya geçildi.
        _meta.Text = data.Meta;
        _body.Child = Render(data);
    }

    /// <summary>Arka planda hazırlanan, iş parçacıkları arasında güvenle taşınabilen içerik (WPF elemanı içermez).</summary>
    private sealed class Data
    {
        public string Meta = "";
        public BitmapSource? Image;
        public string? Text;
        public List<(string Name, bool Folder, string Size)>? Rows;
        public int MoreRows;
        public string? Notice;
    }

    private static Data Prepare(string path)
    {
        if (Directory.Exists(path)) return PrepareFolder(path);

        var info = new FileInfo(path);
        var ext = info.Extension;
        var data = new Data { Meta = $"{Describe(ext)}  ·  {Size(info.Length)}  ·  {info.LastWriteTime.ToString("d MMM yyyy HH:mm", L.Culture)}" };

        if (ImageTypes.Contains(ext) && ReadImage(path) is { } image)
        {
            data.Image = image;
            data.Meta += $"  ·  {image.PixelWidth}×{image.PixelHeight}";
        }
        else if (TextTypes.Contains(ext) || (ext.Length == 0 && info.Length < MaxTextBytes && LooksLikeText(path)))
        {
            data.Text = ReadText(path, info.Length);
        }
        else
        {
            data.Image = ShellIcon.Thumbnail(path, 640);
            if (data.Image is null) data.Notice = "Bu dosya türü için önizleme yok.";
        }
        return data;
    }

    private static Data PrepareFolder(string path)
    {
        var entries = new DirectoryInfo(path).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System })
            .OrderByDescending(e => e.Attributes.HasFlag(FileAttributes.Directory)).ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new Data
        {
            Meta = $"Klasör  ·  {entries.Count} öğe",
            Rows = entries.Take(MaxFolderRows).Select(e =>
            {
                bool folder = e.Attributes.HasFlag(FileAttributes.Directory);
                return (e.Name, folder, folder ? "" : Size(((FileInfo)e).Length));
            }).ToList(),
            MoreRows = Math.Max(0, entries.Count - MaxFolderRows),
        };
    }

    /// <summary>Arayüz iş parçacığında, hazırlanan içerikten gösterilecek elemanı kurar.</summary>
    private static FrameworkElement Render(Data data)
    {
        if (data.Notice is not null) return Message(data.Notice);
        if (data.Image is not null)
            return new Image { Source = data.Image, Stretch = Stretch.Uniform, MaxWidth = 860, MaxHeight = 540, StretchDirection = StretchDirection.DownOnly };
        if (data.Text is not null)
            return new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 540, Width = 760,
                Content = new TextBlock { Text = data.Text, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12.5, Margin = new Thickness(12), TextWrapping = TextWrapping.NoWrap },
            };

        var iconFont = (FontFamily)Application.Current.Resources["IconFont"];
        var list = new StackPanel { Margin = new Thickness(10) };
        foreach (var (name, folder, size) in data.Rows ?? new())
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var glyph = new TextBlock { Text = folder ? "\uE8B7" : "\uE8A5", FontFamily = iconFont, Width = 24, Opacity = 0.75 };
            var sizeText = new TextBlock { Text = size, Opacity = 0.5, FontSize = 11.5, Margin = new Thickness(16, 0, 0, 0) };
            DockPanel.SetDock(glyph, Dock.Left);
            DockPanel.SetDock(sizeText, Dock.Right);
            row.Children.Add(glyph);
            row.Children.Add(sizeText);
            row.Children.Add(new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis });
            list.Children.Add(row);
        }
        if (data.MoreRows > 0)
            list.Children.Add(new TextBlock { Text = L.F($"… ve {data.MoreRows} öğe daha"), Opacity = 0.55, Margin = new Thickness(24, 6, 0, 0) });
        if (list.Children.Count == 0)
            list.Children.Add(new TextBlock { Text = L.T("Bu klasör boş."), Opacity = 0.6 });
        return new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 540, Width = 520 };
    }

    private static BitmapSource? ReadImage(string path)
    {
        try
        {
            int width;
            using (var probe = File.OpenRead(path))
                width = BitmapDecoder.Create(probe, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path);
            if (width > 1720) bitmap.DecodePixelWidth = 1720; // Büyük fotoğraflar belleği şişirmesin; küçükler büyütülmez.
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or InvalidOperationException)
        {
            return null; // Küçük resim yoluna düşer.
        }
    }

    private static string ReadText(string path, long length)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buffer = new byte[Math.Min(length, MaxTextBytes)];
        int read = stream.Read(buffer, 0, buffer.Length);
        var text = DecodeText(buffer.AsSpan(0, read));
        return length > MaxTextBytes ? text + $"\n\n… (dosyanın ilk {MaxTextBytes / 1024} KB'ı gösteriliyor)" : text;
    }

    private static string DecodeText(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes[2..]);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) bytes = bytes[3..];
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // .NET varsayılan olarak Windows kod sayfalarını bilmez.
            return Encoding.GetEncoding(1254).GetString(bytes); // Eski Türkçe dosyalar (Windows-1254).
        }
    }

    private static bool LooksLikeText(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var buffer = new byte[Math.Min(4096, stream.Length)];
            int read = stream.Read(buffer, 0, buffer.Length);
            return !buffer.AsSpan(0, read).Contains((byte)0);
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static TextBlock Message(string text) => new() { Text = text, Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(40) };

    private static string Describe(string ext) => ext.ToLowerInvariant() switch
    {
        ".pdf" => "PDF belgesi", ".docx" or ".doc" => "Word belgesi", ".xlsx" or ".xls" => "Excel çalışma kitabı", ".pptx" or ".ppt" => "PowerPoint sunusu",
        ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm" => "Video", ".mp3" or ".wav" or ".flac" or ".m4a" => "Ses",
        ".zip" or ".rar" or ".7z" => "Arşiv", ".exe" => "Uygulama", "" => "Dosya", var e when ImageTypes.Contains(e) => "Resim",
        var e when TextTypes.Contains(e) => "Metin", var e => $"{e.TrimStart('.').ToUpperInvariant()} dosyası",
    };

    private static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bayt",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024:0.#} MB",
        _ => $"{bytes / 1024.0 / 1024 / 1024:0.##} GB",
    };

    private static List<string> Siblings(string path)
    {
        try
        {
            var parent = Path.GetDirectoryName(path.TrimEnd('\\'));
            if (string.IsNullOrEmpty(parent)) return new List<string> { path };
            var list = new DirectoryInfo(parent).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System })
                .Select(e => e.FullName).ToList();
            list.Sort(StrCmpLogicalW); // Explorer'daki gibi: dosya2, dosya10'dan önce.
            return list;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new List<string> { path };
        }
    }

    private void OpenCurrent()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_siblings[_index]) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Logger.Error("Dosya açılamadı", ex);
        }
    }

    /// <summary>Kapanırken odağı geri vermek yeniden "etkin değil" olayı doğurur; ikinci kez kapatmayı engeller.</summary>
    private void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    /// <summary>Önizleme kapanınca odak, önceki pencereye (Explorer / masaüstü) geri verilir.</summary>
    private void RestoreFocus()
    {
        if (_previous != IntPtr.Zero && IsWindow(_previous)) SetForegroundWindow(_previous);
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int StrCmpLogicalW(string a, string b);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
}

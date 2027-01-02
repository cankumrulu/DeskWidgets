using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.Launcher;

/// <summary>Kullanıcının eklediği dosya, klasör, program ve siteleri tek tıkla açar.</summary>
public partial class LauncherWidget : WidgetBase
{
    private sealed record Shortcut(string Name, string Target);

    private List<Shortcut> _items = new();

    public LauncherWidget()
    {
        InitializeComponent();

        DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
                foreach (var path in paths) Add(path);
        };
        AddButton.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = AddButton };
            menu.Items.Add(Item(L.T("Program ya da dosya…"), AddFile));
            menu.Items.Add(Item(L.T("Klasör…"), AddFolder));
            menu.Items.Add(Item(L.T("Web sitesi…"), AddSite));
            menu.IsOpen = true;
        };
    }

    private static MenuItem Item(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    public override void OnStart()
    {
        try
        {
            _items = JsonSerializer.Deserialize<List<Shortcut>>(GetSetting("items", "[]")) ?? new();
        }
        catch (JsonException ex)
        {
            Logger.Error("Hızlı başlat listesi okunamadı", ex);
        }
        Render();
    }

    private void AddFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = L.T("Eklenecek dosya ya da program"), DereferenceLinks = false };
        if (dialog.ShowDialog() == true) Add(dialog.FileName);
    }

    private void AddFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = L.T("Eklenecek klasör") };
        if (dialog.ShowDialog() == true) Add(dialog.FolderName);
    }

    private void AddSite()
    {
        var input = InputDialog.Show(Window.GetWindow(this), L.T("Web sitesi"), L.T("Adres (ör. youtube.com)"), "")?.Trim();
        if (string.IsNullOrEmpty(input)) return;
        if (!input.Contains("://")) input = "https://" + input;
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return;
        Add(uri.AbsoluteUri);
    }

    private static bool IsSite(string target) => target.StartsWith("http", StringComparison.OrdinalIgnoreCase);

    private void Add(string target)
    {
        if (_items.Any(i => i.Target.Equals(target, StringComparison.OrdinalIgnoreCase))) return;

        var name = IsSite(target) ? new Uri(target).Host.Replace("www.", "")
            : Directory.Exists(target) ? new DirectoryInfo(target).Name
            : Path.GetFileNameWithoutExtension(target);
        _items.Add(new Shortcut(name, target));
        Changed();
    }

    private void Changed()
    {
        SetSetting("items", JsonSerializer.Serialize(_items));
        Render();
    }

    private void Render()
    {
        ItemsPanel.Children.Clear();
        foreach (var shortcut in _items)
        {
            var content = new StackPanel { Width = 58 };
            content.Children.Add(IconFor(shortcut.Target));
            content.Children.Add(new TextBlock
            {
                Text = shortcut.Name,
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            var button = new Button
            {
                Style = (Style)FindResource("IconButton"),
                FontFamily = (FontFamily)FindResource("UiFont"),
                Width = 64,
                Height = 64,
                Margin = new Thickness(2),
                Background = (Brush)FindResource("SubtleFill"),
                Content = content,
                ToolTip = shortcut.Target,
                ContextMenu = new ContextMenu(),
            };
            button.Click += (_, _) => Launch(shortcut.Target);
            button.ContextMenu.Items.Add(Item(L.T("Listeden kaldır"), () =>
            {
                _items.Remove(shortcut);
                Changed();
            }));
            ItemsPanel.Children.Add(button);
        }
        Hint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private UIElement IconFor(string target)
    {
        try
        {
            if (File.Exists(target))
            {
                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(target);
                if (icon is not null)
                    return new Image
                    {
                        Source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()),
                        Width = 28,
                        Height = 28,
                    };
            }
        }
        catch (Exception ex)
        {
            Logger.Error("Simge okunamadı", ex);
        }

        return new TextBlock
        {
            // Dünya, klasör ya da soru işareti.
            Text = IsSite(target) ? "" : Directory.Exists(target) ? "" : "",
            FontFamily = (FontFamily)FindResource("IconFont"),
            FontSize = 24,
            Height = 28,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
    }

    private static void Launch(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Error("Açılamadı", ex);
            Dialogs.Info(null, L.T("Hızlı Başlat"), L.F($"Açılamadı:\n{target}"));
        }
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Raf (Ctrl+Alt+R): <see cref="ShelfView"/>'ı kendi penceresinde, açık kalacak biçimde gösterir.</summary>
public sealed class ShelfWindow : Window
{
    private static ShelfWindow? _open;

    public static void Toggle(WidgetManager manager)
    {
        if (_open is not null)
        {
            _open.Close();
            return;
        }
        _open = new ShelfWindow(manager);
        _open.Show();
        _open.Activate();
    }

    /// <summary>Rafa dışarıdan dosya eklemek için (ör. ekran görüntüsü paneli).</summary>
    public static void Add(WidgetManager manager, IEnumerable<string> paths) => ShelfView.Add(manager, paths);

    private ShelfWindow(WidgetManager manager)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var view = new ShelfView(manager.Settings, manager.Save, showClose: true);
        view.CloseRequested += Close;
        Content = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Child = view };

        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - 560) / 2;
        Top = area.Top + 52;

        // Başlık çubuğu yok: boş yerden tutup taşınır.
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is not (Image or TextBlock)) DragMove();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Closed += (_, _) => _open = null;
    }
}

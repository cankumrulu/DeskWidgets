using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Ekran görüntüleri paneli: <see cref="ScreenView"/>'ı kendi penceresinde gösterir.</summary>
public sealed class ScreenPanel : Window
{
    private static ScreenPanel? _open;

    public static void Toggle(WidgetManager manager)
    {
        if (_open is not null)
        {
            _open.Close();
            return;
        }
        _open = new ScreenPanel(manager);
        _open.Show();
        _open.Activate();
    }

    private ScreenPanel(WidgetManager manager)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var view = new ScreenView(manager, showClose: true);
        view.CloseRequested += Close;
        // Yakalama sırasında panel ekrandan çekilir, bitince geri gelir.
        view.Capturing += capturing =>
        {
            if (capturing) Hide();
            else
            {
                Show();
                Activate();
            }
        };
        Content = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Child = view };

        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - 640) / 2;
        Top = area.Top + 52;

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

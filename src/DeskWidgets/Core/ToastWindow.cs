using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeskWidgets.Core;

/// <summary>Sağ altta beliren bildirim. Odağı çalmaz; tıklayınca kapanır.</summary>
public sealed class ToastWindow : Window
{
    private static readonly List<ToastWindow> Open = new();

    /// <param name="sticky">true ise tıklanana kadar ekranda kalır (hatırlatıcılar).</param>
    public static void Show(string title, string message, bool sticky = false)
    {
        IslandEvents.Send("notice",title);
        var toast = new ToastWindow(title, message);
        Open.Add(toast);
        toast.Show();
        Place();
        // Odakta yalnızca kalıcı bildirimler (hatırlatıcı, pil) ses çıkarır.
        if (sticky || !FocusMode.Active) SystemSounds.Asterisk.Play();

        if (sticky) return;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            toast.Close();
        };
        timer.Start();
    }

    /// <summary>Düğmeli bildirim: 30 sn sonra (fare üstünde değilse) kapanır. confirm=true olan düğme iki tık ister.</summary>
    public static void Ask(string title, string message, params (string Label, bool Confirm, Action Run)[] actions)
    {
        IslandEvents.Send("notice",title);
        var toast = new ToastWindow(title, message);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (label, confirm, run) in actions)
        {
            var button = new Button { Content = label, Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(0, 0, 6, 0), MinWidth = 70 };
            button.Click += (_, _) =>
            {
                if (confirm && !"Eminim".Equals(button.Content)) { button.Content = L.T("Eminim"); return; }
                toast.Close();
                run();
            };
            row.Children.Add(button);
        }
        ((StackPanel)((Border)toast.Content).Child).Children.Insert(2, row);
        Open.Add(toast);
        toast.Show();
        Place();
        SystemSounds.Asterisk.Play();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        timer.Tick += (_, _) =>
        {
            if (toast.IsMouseOver) return;
            timer.Stop();
            toast.Close();
        };
        toast.Closed += (_, _) => timer.Stop();
        timer.Start();
    }

    private static void Place()
    {
        var area = SystemParameters.WorkArea;
        double bottom = area.Bottom - 4;
        foreach (var toast in Open)
        {
            toast.UpdateLayout();
            bottom -= toast.ActualHeight;
            toast.Left = area.Right - toast.ActualWidth - 4;
            toast.Top = bottom;
        }
    }

    private ToastWindow(string title, string message)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        Cursor = Cursors.Hand;

        var texts = new StackPanel();
        texts.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold });
        texts.Children.Add(new TextBlock { Text = message, FontSize = 13, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
        texts.Children.Add(new TextBlock { Text = L.T("Kapatmak için tıkla"), FontSize = 10, Opacity = 0.5, Margin = new Thickness(0, 8, 0, 0) });

        var card = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Width = 300, Child = texts };
        card.SetResourceReference(Border.BorderBrushProperty, "Accent");
        Content = card;

        MouseLeftButtonUp += (_, _) => Close();
        Closed += (_, _) =>
        {
            Open.Remove(this);
            Place();
        };
    }
}

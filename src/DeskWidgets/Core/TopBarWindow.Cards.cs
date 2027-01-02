using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeskWidgets.Tools;

namespace DeskWidgets.Core;

/// <summary>
/// Müzik yokken orta kapsül: tarih, hava ve yaklaşan etkinlik kartları. Kısa tık ya da tekerlek
/// sonraki karta geçer, yatay sürükleme iki yöne gezer. Hiçbir yolu üst paneli açmaz.
/// </summary>
public sealed partial class TopBarWindow
{
    internal const double IdleWidth = 190;
    private const double SwipeDistance = 24;
    private static readonly (string Id, string Name)[] CardKinds = [("date", "Tarih"), ("weather", "Hava durumu"), ("event", "Yaklaşan etkinlik")];
    private int _idleIndex;
    private string? _idleShown, _weatherCard;
    private Point? _swipeFrom;

    /// <summary>Gösterilebilecek kartlar; kapatılan ya da verisi olmayan listede yoktur.</summary>
    internal List<(string Id, string Glyph, string Text)> IdleCards(DateTime now)
    {
        var hidden = _manager.Settings.HiddenIdleCards;
        var cards = new List<(string, string, string)>();
        if (!hidden.Contains("date")) cards.Add(("date", "\uE787", now.ToString("d MMMM dddd", Tr)));
        if (!hidden.Contains("weather") && _weatherCard != null) cards.Add(("weather", "\uE9CA", _weatherCard));
        if (!hidden.Contains("event") && UpcomingText(now) is { } upcoming) cards.Add(("event", "\uE823", upcoming));
        return cards;
    }

    /// <summary>Bir hafta içindeki ilk takvim etkinliği ya da hatırlatıcı.</summary>
    private string? UpcomingText(DateTime now)
    {
        var ev = CalendarFeed.Next(now, TimeSpan.FromDays(7));
        var reminder = _manager.Settings.Reminders.Where(r => r.When > now && r.When <= now.AddDays(7)).MinBy(r => r.When);
        var (when, title) = ev != null && (reminder == null || ev.Start <= reminder.When) ? (ev.Start, ev.Title)
            : reminder != null ? (reminder.When, reminder.Text) : (default, (string?)null);
        if (title == null) return null;
        var day = when.Date <= now.Date ? "" : when.Date == now.Date.AddDays(1) ? L.T("Yarın") + " " : when.ToString("d MMM ", Tr);
        return $"{day}{when:HH:mm}  {title}";
    }

    private void ShowIdle(int animate = 0)
    {
        if (_snapshot != null) return;
        var cards = IdleCards(DateTime.Now);
        var card = cards.Count == 0 ? (Id: "", Glyph: "\uE8D6", Text: L.T("Müzik"))
            : cards[_idleIndex = ((_idleIndex % cards.Count) + cards.Count) % cards.Count];
        var shown = card.Id + "|" + card.Text;
        // Sabit genişlik: kart değişince komşular yerinden oynamaz.
        _song.Width = cards.Count == 0 ? double.NaN : IdleWidth;
        _song.TextAlignment = TextAlignment.Center;
        if (shown == _idleShown) return;
        _idleShown = shown;
        _song.Text = card.Text;
        _song.ToolTip = card.Text;
        _play.Content = Glyph(card.Glyph);
        _play.ToolTip = cards.Count > 1 ? L.T("Sonraki kart · sağ tık: kartları seç") : L.T("Sağ tık: kartları seç");
        if (animate == 0 || !SystemParameters.ClientAreaAnimation) return;
        var slide = new TranslateTransform();
        _song.RenderTransform = slide;
        var time = TimeSpan.FromMilliseconds(180);
        slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(14 * animate, 0, time)
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        _song.BeginAnimation(OpacityProperty, new DoubleAnimation(.2, 1, time) { FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Müzik gelince kart görünümünden çıkar.</summary>
    private void LeaveIdle()
    {
        _idleShown = null;
        _song.Width = double.NaN;
        _song.TextAlignment = TextAlignment.Left;
    }

    internal void StepIdle(int direction)
    {
        if (_snapshot != null) return;
        _idleIndex += direction;
        ShowIdle(direction);
        UpdateResponsiveLayout();
    }

    private void BuildIdleGestures()
    {
        _mediaPanel.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _swipeFrom = _snapshot == null ? e.GetPosition(this) : null;
            // Yazının üstünde başlayan sürükleme kapsülün dışında bırakılsa da izlenir.
            if (_swipeFrom != null && !_play.IsMouseOver) _mediaPanel.CaptureMouse();
        };
        _mediaPanel.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_swipeFrom is not { } from) return;
            _swipeFrom = null;
            double moved = e.GetPosition(this).X - from.X;
            bool captured = _mediaPanel.IsMouseCaptured;
            if (Math.Abs(moved) >= SwipeDistance)
            {
                // Sürüklemenin sonunda ayrıca tıklama tetiklenmez.
                e.Handled = true;
                Mouse.Capture(null);
                StepIdle(moved < 0 ? 1 : -1);
            }
            else if (captured)
            {
                e.Handled = true;
                _mediaPanel.ReleaseMouseCapture();
                if (_mediaPanel.IsMouseOver) StepIdle(1);
            }
        };
        _mediaPanel.MouseWheel += (_, e) =>
        {
            if (_snapshot != null) return;
            e.Handled = true;
            StepIdle(e.Delta < 0 ? 1 : -1);
        };
        _mediaPanel.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            ShowCardMenu();
        };
    }

    private void ShowCardMenu()
    {
        if (_openPopup != null) _openPopup.IsOpen = false;
        var list = new StackPanel { MinWidth = 210 };
        var hidden = _manager.Settings.HiddenIdleCards;
        foreach (var (id, name) in CardKinds)
        {
            var button = BarButton("", L.T("Müzik yokken gösterilir"), null);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            void Label() => button.Content = (hidden.Contains(id) ? "      " : "✓  ") + L.T(name);
            button.Click += (_, _) =>
            {
                if (!hidden.Remove(id)) hidden.Add(id);
                _manager.Save();
                Label();
                if (id == "weather") _weatherAt = DateTime.Now;
                ShowIdle();
            };
            Label();
            list.Children.Add(button);
        }
        var popup = Popup(_items["media"], list);
        _openPopup = popup;
        popup.Closed += (_, _) => { if (_openPopup == popup) _openPopup = null; };
        popup.IsOpen = true;
    }

    /// <summary>Hava verisi üst çubuktaki öğe ya da boş kapsüldeki kart istiyorsa alınır.</summary>
    private bool WeatherWanted() => !_manager.Settings.HiddenBarItems.Contains("weather")
        || _snapshot == null && !_manager.Settings.HiddenBarItems.Contains("media") && !_manager.Settings.HiddenIdleCards.Contains("weather");
}

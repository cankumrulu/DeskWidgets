using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DeskWidgets.Core;

public sealed partial class TopBarWindow
{
    private DockPanel? _layoutLeft;
    private StackPanel? _layoutRight;
    private Button? _overflow;
    private Popup? _overflowPopup;
    private IReadOnlySet<string> _overflowed = new HashSet<string>();
    private readonly List<(string Key, TextBlock Text)> _overflowRows = new();
    private bool _layingOut, _compact, _closed;
    internal IReadOnlySet<string> OverflowedItems => _overflowed;

    private void UpdateResponsiveLayout()
    {
        if (_layingOut || _closed || _layoutLeft is null || _layoutRight is null || _overflow is null || _clock is null || ActualWidth <= 0) return;
        _layingOut = true;
        try
        {
            void Form(bool compact)
            {
                _compact = compact;
                _app.MaxWidth = compact ? Math.Clamp(ActualWidth * .18, 36, 120) : 160;
                _title.MaxWidth = compact ? 90 : 180;
                _song.MaxWidth = compact ? 145 : 180;
                _clock.Width = compact ? 58 : 143;
                _clock.Content = DateTime.Now.ToString(compact ? "HH:mm" : "d MMM ddd   HH:mm", Tr);
                _clock.ToolTip = DateTime.Now.ToString("d MMMM yyyy dddd HH:mm", Tr) + L.T(" · Takvim ve hatırlatıcılar");
                RenderUsage();
            }
            static double WidthOf(FrameworkElement element)
            { element.Measure(new Size(double.PositiveInfinity, BarHeight)); return element.DesiredSize.Width; }
            double FixedWidth() => _layoutLeft.Margin.Left + _layoutRight.Margin.Right +
                _layoutLeft.Children.OfType<FrameworkElement>().Where(element => !_items.Values.Contains(element)).Sum(WidthOf);
            List<BarWidth> Widths()
            {
                var list = new List<BarWidth>();
                foreach (var (key, holder) in _items)
                {
                    if (Off(key) || holder is not Border { Child: FrameworkElement child } || child.Visibility != Visibility.Visible) continue;
                    double width = WidthOf(child) + holder.Margin.Left + holder.Margin.Right;
                    if (width > 0) list.Add(new(key, width));
                }
                return list;
            }
            Form(false); var widths = Widths(); double fixedWidth = FixedWidth();
            double available = Math.Max(0, ActualWidth - 64);
            var pinned = _manager.Settings.BarPinned;
            bool OnLeft(string key) => _items[key].Parent == _layoutLeft;
            double Side(bool left) => widths.Where(w => w.Key != "media" && OnLeft(w.Key) == left)
                .Sum(w => w.Width) + (left ? fixedWidth : 0);
            if (fixedWidth + widths.Sum(item => item.Width) > available ||
                (widths.Any(w=>w.Key=="media") && 2*Math.Max(Side(true),Side(false))+160 > available))
            { Form(true); widths = Widths(); fixedWidth = FixedWidth(); }
            var hidden = new HashSet<string>();
            double mediaWidth = 0;
            if (widths.Any(w => w.Key == "media") && available >= 540)
            {
                double budget = (available - 192) / 2;
                var left = widths.Where(w => OnLeft(w.Key)).ToArray();
                var right = widths.Where(w => w.Key != "media" && !OnLeft(w.Key)).ToArray();
                hidden.UnionWith(TopBarOverflowPolicy.Fit(budget, fixedWidth, left, 0, pinned));
                hidden.UnionWith(TopBarOverflowPolicy.Fit(budget, hidden.Count > 0 ? 36 : 0, right, hidden.Count > 0 ? 0 : 36, pinned));
                double l = fixedWidth + left.Where(w => !hidden.Contains(w.Key)).Sum(w => w.Width);
                double r = right.Where(w => !hidden.Contains(w.Key)).Sum(w => w.Width) + (hidden.Count > 0 ? 36 : 0);
                mediaWidth = Math.Clamp(available - 2*Math.Max(l,r), 0, 245);
            }
            else
            {
                bool moveMedia = widths.Any(w => w.Key == "media");
                if (moveMedia) hidden.Add("media");
                hidden.UnionWith(TopBarOverflowPolicy.Fit(available, fixedWidth + (moveMedia ? 36 : 0),
                    widths.Where(w=>w.Key!="media").ToList(), moveMedia ? 0 : 36, pinned));
            }
            _items["media"].MaxWidth = mediaWidth;
            if (!_overflowed.SetEquals(hidden) && _overflowPopup?.IsOpen == true) _overflowPopup.IsOpen = false;
            if (hidden.Count == 0 && _openPopup?.PlacementTarget == _overflow) _openPopup.IsOpen = false;
            _overflowed = hidden;
            var active = widths.Select(item => item.Key).ToHashSet();
            foreach (var (key, holder) in _items)
                holder.Visibility = active.Contains(key) && !hidden.Contains(key) ? Visibility.Visible : Visibility.Collapsed;
            _overflow.Width = 32;
            _overflow.Visibility = hidden.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            _rightShell.Visibility = _layoutRight.Children.OfType<FrameworkElement>().Any(e=>e.Visibility == Visibility.Visible)
                ? Visibility.Visible : Visibility.Collapsed;
            if (_items["media"].Visibility != Visibility.Visible) ClosePlayer();
            _overflow.ToolTip = L.T("Diğer öğeler · ") + hidden.Count + L.T(" öğe");
            foreach (var row in _overflowRows) row.Text.Text = OverflowSummary(row.Key);
            // Genişlik yeniden hesaplandı; balonun yeri ölçüm bitince güncellenir.
            if (_bubble != null) Dispatcher.BeginInvoke(PlaceBubble, System.Windows.Threading.DispatcherPriority.Loaded);
        }
        finally { _layingOut = false; }
    }

    private static string OverflowName(string key) => Items.FirstOrDefault(item => item.Key == key).Name ?? (key switch
    {
        "panel" => "Üst panel", "command" => "Komut kutusu", "control" => "Denetim merkezi", "clock" => "Takvim ve saat", _ => key
    });
    private string OverflowSummary(string key) => key switch
    {
        "title" => _title.Text, "media" => _song.Text, "claude" => _claude.Text, "codex" => _codex.Text,
        "load" => _load.Text + "  " + _ram.Text, "screen" => _screen.Text, "battery" => _battery.Text,
        "weather" => _weather.ToolTip?.ToString() ?? "", "reminder" => _reminder.Content?.ToString() ?? "",
        "clock" => DateTime.Now.ToString("d MMMM dddd HH:mm", Tr),
        "volume" => _volume.Content is StackPanel content ? string.Join("", content.Children.OfType<TextBlock>().Select(text => text.Text).Where(text => text.TrimStart().StartsWith('%'))) : "Ses düzeyi",
        _ => "Açmak için tıkla"
    };
    private void ShowOverflow()
    {
        if (_overflow is null || _overflowed.Count == 0) return;
        if (_openPopup?.IsOpen == true && _openPopup.PlacementTarget == _overflow) { _openPopup.IsOpen = false; return; }
        if (_openPopup is not null) _openPopup.IsOpen = false;
        _overflowRows.Clear();
        var list = new StackPanel { Width = 310 };
        var scroller = new ScrollViewer { Content = list, MaxHeight = Math.Max(120, SystemParameters.WorkArea.Height * .7), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var popup = Popup(_overflow, scroller);
        void AddAction(string title, Action action, string? key = null)
        {
            var content = new StackPanel();
            var name = new TextBlock { Text = title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
            content.Children.Add(name);
            if (key is not null)
            {
                var detail = new TextBlock { Text = OverflowSummary(key), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
                detail.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary"); content.Children.Add(detail); _overflowRows.Add((key, detail));
            }
            var button = BarButton(content, title, () => { popup.IsOpen = false; action(); });
            System.Windows.Automation.AutomationProperties.SetName(button, title);
            button.HorizontalContentAlignment = HorizontalAlignment.Left; button.Margin = new Thickness(2, 3, 2, 3);
            list.Children.Add(button);
        }
        foreach (string key in _items.Keys.Where(_overflowed.Contains))
        {
            if (key == "tools" && _items[key] is Border { Child: Panel tools })
            {
                foreach (var original in tools.Children.OfType<Button>())
                    AddAction(original.ToolTip?.ToString() ?? "Araç", () => original.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            }
            else if (key=="load" || key=="screen" || key=="control")
            {
                var originalButton=(Button)((Border)_items[key]).Child;
                AddAction(OverflowName(key),()=>originalButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)),key);
                if (key==new[]{"load","screen","control"}.First(_overflowed.Contains))
                    AddAction(L.T("Sistem özeti"),()=>ShowQuick(_overflow,key));
            }
            else if (key=="battery") AddAction(L.T("Pil"),()=>ShowQuick(_overflow,"battery"),key);
            else if (key == "media")
            {
                if (_snapshot == null) { AddAction(_song.Text, () => StepIdle(1)); continue; }
                AddAction("Önceki parça", () => _ = _media.PreviousAsync());
                AddAction("Oynat / duraklat", () => _ = _media.TogglePlayPauseAsync(), key);
                AddAction("Sonraki parça", () => _ = _media.NextAsync());
            }
            else if (_items[key] is Border { Child: Button original })
                AddAction(OverflowName(key), () => original.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), key);
            else
            {
                var title = new TextBlock { Text = OverflowName(key), FontSize = 13, Margin = new Thickness(8, 6, 8, 0) };
                var detail = new TextBlock { Text = OverflowSummary(key), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 0, 8, 6) };
                detail.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                list.Children.Add(title); list.Children.Add(detail); _overflowRows.Add((key, detail));
            }
        }
        scroller.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { popup.IsOpen = false; e.Handled = true; } };
        popup.Closed += (_, _) => { _overflowRows.Clear(); if (_openPopup == popup) _openPopup = null; if (_overflowPopup == popup) _overflowPopup = null; };
        _openPopup = popup; _overflowPopup = popup; popup.IsOpen = true;
    }

    private UIElement VisibleAnchor(UIElement anchor) => anchor.IsVisible && anchor.RenderSize.Width > 2 ? anchor : _overflow ?? anchor;
}

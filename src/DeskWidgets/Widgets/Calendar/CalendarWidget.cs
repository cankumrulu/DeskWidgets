using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;

namespace DeskWidgets.Widgets.Calendar;

/// <summary>Tarih, bu haftanın günleri ve yaklaşan etkinlikler. Bağlı takvimleri ve hatırlatıcıları kullanır.</summary>
public sealed class CalendarWidget : WidgetBase
{
    internal sealed record Entry(DateTime When, string Text, bool AllDay);

    private readonly StackPanel _root = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };
    internal Func<IEnumerable<Reminder>> Reminders = () => Array.Empty<Reminder>();

    /// <summary>Karttaki + düğmesiyle eklenen hatırlatıcı; bağlı değilse düğme görünmez.</summary>
    internal Action<Reminder>? Add;

    private void Ask()
    {
        var input = InputDialog.Show(Window.GetWindow(this), L.T("Etkinlik ekle"), L.T("Örnek: 15:30 diş hekimi ya da 20.10 09:00 sınav"), "");
        if (input is null) return;
        if (TimeInput.ParseEntry(input, DateTime.Now) is not { } entry)
        {
            Dialogs.Info(null, L.T("Etkinlik ekle"), L.T("Saat anlaşılamadı. Örnek: 15:30 diş hekimi"));
            return;
        }
        Add?.Invoke(entry);
        Refresh();
    }

    public CalendarWidget()
    {
        var card = new Border { Child = _root, Width = (double)Application.Current.FindResource("CardWidth") };
        card.SetResourceReference(StyleProperty, "WidgetCard");
        Content = card;
        _timer.Tick += (_, _) => Refresh();
    }

    public override void OnStart()
    {
        CalendarFeed.Changed += Queue;
        _timer.Start();
        Refresh();
    }

    public override void OnStop()
    {
        CalendarFeed.Changed -= Queue;
        _timer.Stop();
    }

    private void Queue() => Dispatcher.BeginInvoke(Refresh);

    private void Refresh() => Render(DateTime.Now, CalendarFeed.Events.Select(e => new Entry(e.Start, e.Title, e.AllDay))
        .Concat(Reminders().Select(r => new Entry(r.When, r.Text, false))));

    /// <summary>Gün adı yalnızca önümüzdeki altı gün için yeterlidir; daha ilerisi tarihle yazılır.</summary>
    internal static string DayLabel(DateTime now, DateTime when) =>
        when.ToString((when.Date - now.Date).TotalDays < 7 ? "ddd" : "d MMM", L.Culture);

    internal static IReadOnlyList<Entry> Upcoming(DateTime now, IEnumerable<Entry> entries, int count = 3) =>
        entries.Where(e => e.AllDay ? e.When.Date >= now.Date : e.When >= now).OrderBy(e => e.When).Take(count).ToList();

    internal void Render(DateTime now, IEnumerable<Entry> entries)
    {
        _root.Children.Clear();
        var header = new DockPanel();
        if (Add is not null)
        {
            var add = new Button { Content = "\uE710", FontSize = 12, Width = 26, Height = 26, ToolTip = L.T("Etkinlik ekle") };
            add.SetResourceReference(StyleProperty, "IconButton");
            add.Click += (_, _) => Ask();
            DockPanel.SetDock(add, Dock.Right);
            header.Children.Add(add);
        }
        header.Children.Add(new TextBlock { Text = now.ToString("dddd, d MMMM", L.Culture), FontSize = 16, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center });
        _root.Children.Add(header);

        var week = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 12, -4, 0) };
        var monday = now.Date.AddDays(-(((int)now.DayOfWeek + 6) % 7));
        for (int i = 0; i < 7; i++)
        {
            var day = monday.AddDays(i);
            bool today = day == now.Date;
            var cell = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var name = new TextBlock { Text = day.ToString("ddd", L.Culture), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
            name.SetResourceReference(TextBlock.ForegroundProperty, today ? "TextPrimary" : "TextSecondary");
            var number = new TextBlock
            {
                Text = day.Day.ToString(), FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, FontWeight = today ? FontWeights.Bold : FontWeights.Normal,
            };
            var dot = new Border { Width = 27, Height = 27, CornerRadius = new CornerRadius(13.5), Margin = new Thickness(0, 5, 0, 0), Child = number };
            if (today)
            {
                dot.SetResourceReference(Border.BackgroundProperty, "Accent");
                number.SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
            }
            cell.Children.Add(name);
            cell.Children.Add(dot);
            week.Children.Add(cell);
        }
        _root.Children.Add(week);

        var line = new Border { Height = 1, Margin = new Thickness(0, 12, 0, 6) };
        line.SetResourceReference(Border.BackgroundProperty, "CardBorder");
        _root.Children.Add(line);

        var next = Upcoming(now, entries);
        if (next.Count == 0)
        {
            var empty = new TextBlock { Text = L.T("Yaklaşan etkinlik yok"), FontSize = 12, Margin = new Thickness(0, 4, 0, 0) };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            _root.Children.Add(empty);
        }
        foreach (var entry in next)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 1, 10, 1) };
            bar.SetResourceReference(Border.BackgroundProperty, "Accent");
            string when = entry.AllDay ? "" : entry.When.ToString("HH:mm", L.Culture);
            if (entry.When.Date != now.Date) when = (DayLabel(now, entry.When) + " " + when).Trim();
            else if (entry.AllDay) when = L.T("Bugün");
            var time = new TextBlock { Text = when, FontSize = 12.5, FontWeight = FontWeights.SemiBold, MinWidth = 44, Margin = new Thickness(0, 0, 10, 0) };
            // Uzun tatil adları iki satıra sarar; ondan uzunu kesilir.
            var (title, unsure) = Unsure(entry.Text);
            var text = new TextBlock { Text = title, FontSize = 12.5, TextWrapping = TextWrapping.Wrap,
                MaxHeight = 36, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = unsure ? entry.Text : null };
            DockPanel.SetDock(bar, Dock.Left);
            DockPanel.SetDock(time, Dock.Left);
            row.Children.Add(bar);
            row.Children.Add(time);
            row.Children.Add(text);
            _root.Children.Add(row);
        }
    }

    /// <summary>Tatil takviminin uzun "(kesin değil)" eki yerine başa "≈" konur; tam ad ipucunda kalır.</summary>
    internal static (string Title, bool Unsure) Unsure(string title)
    {
        foreach (var mark in new[] { " (kesin değil)", " (tentative)" })
            if (title.EndsWith(mark, StringComparison.OrdinalIgnoreCase)) return ("≈ " + title[..^mark.Length], true);
        return (title, false);
    }
}

using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DeskWidgets.Tools;

namespace DeskWidgets.Core;

/// <summary>Üst çubuktaki saate basınca açılan takvim: ay görünümü, günün hatırlatıcıları ve hızlı ekleme.</summary>
public sealed class CalendarPanel
{
    private static CultureInfo Tr => L.Culture;
    private static string[] DayNames => L.Language == "en" ? new[] { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" } : new[] { "Pt", "Sa", "Ça", "Pe", "Cu", "Ct", "Pz" };

    private readonly WidgetManager _manager;
    private readonly AssistantService _assistant;
    private readonly StackPanel _root = new() { Width = 300 };
    private readonly TextBlock _status = new() { FontSize = 11, Opacity = 0.7, Margin = new Thickness(6, 4, 6, 0), TextWrapping = TextWrapping.Wrap };
    private DateTime _month, _selected;
    private TextBox? _input;

    public static FrameworkElement Build(WidgetManager manager, AssistantService assistant) =>
        new CalendarPanel(manager, assistant)._root;

    private CalendarPanel(WidgetManager manager, AssistantService assistant)
    {
        _manager = manager;
        _assistant = assistant;
        _selected = DateTime.Today;
        _month = new DateTime(_selected.Year, _selected.Month, 1);
        Rebuild();
        // Takvim indirilince panel kendini yeniler; kapanınca aboneliği bırakır.
        void OnFeed() => _root.Dispatcher.BeginInvoke(Rebuild);
        _root.Loaded += (_, _) => { CalendarFeed.Changed -= OnFeed; CalendarFeed.Changed += OnFeed; };
        _root.Unloaded += (_, _) => CalendarFeed.Changed -= OnFeed;
    }

    private void Rebuild()
    {
        var typed = _input?.Text ?? "";
        _root.Children.Clear();
        _root.Children.Add(Header());
        _root.Children.Add(MonthNav());
        _root.Children.Add(MonthGrid());
        _root.Children.Add(DayList());
        _root.Children.Add(QuickAdd(typed));
        _root.Children.Add(_status);
        _root.Children.Add(FeedFooter());
    }

    private FrameworkElement FeedFooter()
    {
        var box = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        if (!CalendarFeed.Connected)
        {
            var connect = LinkButton(L.T("Takvim bağla (Google / Outlook ICS)…"), L.T("Gizli ICS adresini yapıştır; olaylar burada ve üst çubukta görünür"), ConnectFeed);
            row.Children.Add(connect);
        }
        else
        {
            string when = CalendarFeed.Updated is { } u ? $"Takvim bağlı · {u:HH:mm} güncellendi" : CalendarFeed.Problem is null ? "Takvim bağlı · indiriliyor…" : "Takvim bağlı";
            row.Children.Add(new TextBlock { Text = when, FontSize = 11, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 4) });
            row.Children.Add(LinkButton(L.T("Yenile"), L.T("Şimdi indir"), () => _ = CalendarFeed.RefreshAsync()));
            row.Children.Add(LinkButton(L.T("Takvim ekle"), L.T("Bir takvim daha bağla"), ConnectFeed));
            var calendars = CalendarFeed.Calendars;
            Button? remove = null;
            remove = LinkButton(L.T("Kaldır"), L.T("Bağlantıyı ve indirilen olayları sil"), () =>
            {
                if (calendars.Count == 1)
                {
                    CalendarFeed.Remove(calendars[0].Url);
                    Rebuild();
                    return;
                }
                var menu = new ContextMenu { PlacementTarget = remove };
                foreach (var (url, name) in calendars)
                {
                    var item = new MenuItem { Header = name.Replace("_", "__") };
                    item.Click += (_, _) => { CalendarFeed.Remove(url); Rebuild(); };
                    menu.Items.Add(item);
                }
                menu.IsOpen = true;
            });
            row.Children.Add(remove);
        }
        if (!CalendarFeed.HolidaysShown)
            row.Children.Add(LinkButton(L.T("Resmi tatilleri göster"), L.T("Google'ın herkese açık Türkiye tatil takvimini ekler; \"Kaldır\" ile çıkar"), () =>
            {
                _status.Text = CalendarFeed.Connect(CalendarFeed.HolidayUrl) ?? L.T("Resmi tatiller ekleniyor…");
                Rebuild();
            }));
        box.Children.Add(row);
        if (CalendarFeed.Connected && CalendarFeed.Problem is { } problem)
            box.Children.Add(new TextBlock { Text = problem, FontSize = 11, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 4, 6, 0), Foreground = Brushes.IndianRed });
        return box;
    }

    private void ConnectFeed()
    {
        string? text = InputDialog.Show(null, L.T("Takvim bağla"),
            L.T("Google Takvim: Ayarlar > takvimin ayarları > \"iCal biçimindeki gizli adres\".\nOutlook: Takvimi yayınla > ICS bağlantısı.\nAdres gizlidir; yalnızca bu bilgisayarda saklanır."), "");
        if (string.IsNullOrWhiteSpace(text)) return; // Boş bırakmak bağlı takvimlere dokunmaz.
        if (CalendarFeed.Connect(text) is { } error) _status.Text = error;
        else _status.Text = L.T("Bağlandı, takvim indiriliyor…");
        Rebuild();
    }

    private static Button LinkButton(string text, string tip, Action click)
    {
        var button = new Button { Content = text, ToolTip = tip, Style = (Style)Application.Current.FindResource("PanelButton"), Margin = new Thickness(0, 0, 6, 4), FontSize = 11.5, Padding = new Thickness(8, 3, 8, 3) };
        button.Click += (_, _) => click();
        return button;
    }

    private static FrameworkElement Header()
    {
        var now = DateTime.Now;
        var grid = new Grid { Margin = new Thickness(6, 2, 6, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        grid.Children.Add(new TextBlock { Text = now.Day.ToString(), FontSize = 44, FontWeight = FontWeights.Light, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center });
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var weekday = new TextBlock { Text = now.ToString("dddd", Tr), FontSize = 17, FontWeight = FontWeights.SemiBold };
        weekday.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        info.Children.Add(weekday);
        info.Children.Add(new TextBlock
        {
            Text = L.F($"{now.ToString("MMMM yyyy", Tr)}  ·  Hafta {ISOWeek.GetWeekOfYear(now)}  ·  {now:HH:mm}"),
            FontSize = 12, Opacity = 0.75,
        });
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);
        return grid;
    }

    private FrameworkElement MonthNav()
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock { Text = _month.ToString("MMMM yyyy", Tr), FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        // Ay başlığına basınca bugüne dön.
        title.Cursor = Cursors.Hand;
        title.ToolTip = L.T("Bugüne dön");
        title.MouseLeftButtonUp += (_, _) => Go(DateTime.Today);
        Grid.SetColumn(title, 1);

        var previous = NavButton("", L.T("Önceki ay"), () => Go(_month.AddMonths(-1), keepDay: false));
        var next = NavButton("", L.T("Sonraki ay"), () => Go(_month.AddMonths(1), keepDay: false));
        Grid.SetColumn(next, 2);
        grid.Children.Add(previous);
        grid.Children.Add(title);
        grid.Children.Add(next);
        return grid;
    }

    private void Go(DateTime date, bool keepDay = true)
    {
        _month = new DateTime(date.Year, date.Month, 1);
        if (keepDay) _selected = date.Date;
        Rebuild();
    }

    private static Button NavButton(string glyph, string tip, Action click)
    {
        var button = new Button { Content = glyph, ToolTip = tip, Style = (Style)Application.Current.FindResource("IconButton"), Width = 28, Height = 28, FontSize = 12 };
        button.Click += (_, _) => click();
        return button;
    }

    private FrameworkElement MonthGrid()
    {
        var grid = new UniformGrid { Columns = 7 };
        foreach (var name in DayNames)
            grid.Children.Add(new TextBlock { Text = name, FontSize = 11, Opacity = 0.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 4) });

        // Hafta pazartesi başlar.
        int offset = ((int)_month.DayOfWeek + 6) % 7;
        var start = _month.AddDays(-offset);
        var reminderDays = _manager.Settings.Reminders.Select(r => r.When.Date).ToHashSet();
        foreach (var e in CalendarFeed.Events)
            for (var d = e.Start.Date; d <= (e.End > e.Start ? e.End.AddTicks(-1) : e.End).Date; d = d.AddDays(1)) reminderDays.Add(d);
        for (int i = 0; i < 42; i++)
            grid.Children.Add(DayCell(start.AddDays(i), reminderDays));
        return grid;
    }

    private FrameworkElement DayCell(DateTime date, HashSet<DateTime> reminderDays)
    {
        bool today = date == DateTime.Today, selected = date == _selected, inMonth = date.Month == _month.Month;
        var number = new TextBlock { Text = date.Day.ToString(), HorizontalAlignment = HorizontalAlignment.Center, FontSize = 13 };
        var dot = new Ellipse { Width = 4, Height = 4, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 1, 0, 0), Opacity = reminderDays.Contains(date) ? 1 : 0 };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(number);
        stack.Children.Add(dot);

        var cell = new Border { Height = 36, Margin = new Thickness(1), CornerRadius = new CornerRadius(10), Cursor = Cursors.Hand, Background = Brushes.Transparent, Child = stack, BorderThickness = new Thickness(1.5) };
        if (today)
        {
            cell.SetResourceReference(Border.BackgroundProperty, "Accent");
            number.Foreground = Brushes.Black;
            dot.Fill = Brushes.Black;
        }
        else
        {
            dot.SetResourceReference(Shape.FillProperty, "Accent");
            number.Opacity = inMonth ? 1 : 0.35;
        }
        if (selected) cell.SetResourceReference(Border.BorderBrushProperty, "Accent");

        cell.MouseLeftButtonUp += (_, _) => Go(date);
        return cell;
    }

    private FrameworkElement DayList()
    {
        var box = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        string label = _selected == DateTime.Today ? L.T("Bugün")
            : _selected == DateTime.Today.AddDays(1) ? L.T("Yarın")
            : _selected == DateTime.Today.AddDays(-1) ? L.T("Dün")
            : _selected.ToString("d MMMM dddd", Tr);
        box.Children.Add(new TextBlock { Text = label, FontSize = 11, Opacity = 0.65, Margin = new Thickness(6, 0, 0, 3) });

        var items = _manager.Settings.Reminders.Where(r => r.When.Date == _selected).OrderBy(r => r.When).ToList();
        var events = CalendarFeed.On(_selected).ToList();
        if (items.Count == 0 && events.Count == 0)
            box.Children.Add(new TextBlock { Text = CalendarFeed.Connected ? L.T("Bu gün için hatırlatıcı ya da etkinlik yok.") : L.T("Bu gün için hatırlatıcı yok."), FontSize = 12, Opacity = 0.5, Margin = new Thickness(6, 2, 6, 2) });

        foreach (var ev in events) box.Children.Add(EventRow(ev));

        foreach (var reminder in items)
        {
            var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var time = new TextBlock { Text = reminder.When.ToString("HH:mm"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            time.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            var text = new TextBlock { Text = reminder.Text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = reminder.Text };
            Grid.SetColumn(text, 1);

            var delete = NavButton("", L.T("Sil"), () =>
            {
                _assistant.RemoveReminder(reminder);
                Rebuild();
            });
            delete.Width = delete.Height = 24;
            Grid.SetColumn(delete, 2);
            row.Children.Add(time);
            row.Children.Add(text);
            row.Children.Add(delete);
            box.Children.Add(row);
        }
        return box;
    }

    private FrameworkElement EventRow(CalendarEvent ev)
    {
        var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        string span = ev.AllDay ? "Tüm gün"
            : ev.Start.Date < _selected ? "Sürüyor"
            : ev.End > ev.Start && ev.End.Date == ev.Start.Date ? $"{ev.Start:HH:mm}–{ev.End:HH:mm}" : ev.Start.ToString("HH:mm");
        var time = new TextBlock { Text = span, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        time.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = ev.Title, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = ev.Title });
        if (!string.IsNullOrWhiteSpace(ev.Location) && ev.JoinUrl is null)
            text.Children.Add(new TextBlock { Text = ev.Location, FontSize = 10.5, Opacity = 0.55, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = ev.Location });
        Grid.SetColumn(text, 1);
        row.Children.Add(time);
        row.Children.Add(text);
        if (ev.JoinUrl is { } url)
        {
            var join = LinkButton(L.T("Katıl"), url, () => OpenUrl(url));
            join.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(join, 2);
            row.Children.Add(join);
        }
        return row;
    }

    private static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Logger.Error("Toplantı bağlantısı açılamadı", ex); }
    }

    private FrameworkElement QuickAdd(string typed)
    {
        _input = new TextBox { Style = (Style)Application.Current.FindResource("CardTextBox"), Text = typed, MaxLength = 120 };
        var hint = new TextBlock
        {
            Text = L.T("18:30 spor  ·  yarın 09:00 toplantı"), Opacity = 0.45, FontSize = 12, IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0),
        };
        void ShowHint() => hint.Visibility = _input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _input.TextChanged += (_, _) => ShowHint();
        ShowHint();

        _input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            Add(_input.Text);
        };

        var holder = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        holder.Children.Add(_input);
        holder.Children.Add(hint);
        return holder;
    }

    private void Add(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if (CommandEngine.ParseDated(text, DateTime.Now, _selected) is not var (when, message))
        {
            _status.Text = L.T("Anlayamadım. Örnek: 18:30 spor, yarın 09:00 toplantı, cuma 14:00 doktor, 24.12 20:00 yemek");
            return;
        }
        _assistant.AddReminder(when, message);
        _input!.Text = "";
        Go(when);
        _status.Text = L.F($"Eklendi: {when.ToString("d MMM HH:mm", Tr)}  {message}");
    }
}

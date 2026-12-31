using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>
/// Pano geçmişi görünümü: ara, türe göre süz, Enter ya da tıkla seç; Ctrl+P sabitler, Ctrl+D siler, Tab türü değiştirir.
/// Seçimi ne yapacağına barındıran karar verir (yapıştırmak, kopyalamak).
/// </summary>
public sealed class ClipboardView : UserControl
{

    private static readonly (string Name, ClipKind? Kind)[] Filters =
    {
        (L.T("Tümü"), null), (L.T("Metin"), ClipKind.Text), (L.T("Bağlantılar"), ClipKind.Link), (L.T("Resimler"), ClipKind.Image),
    };

    private readonly Func<IReadOnlyList<ClipItem>> _items;
    private readonly Action<ClipItem> _remove;
    private readonly Action<ClipItem> _activate;
    private readonly Action _escape;
    private readonly Action<ClipItem> _pin;
    private readonly Func<string> _statusText;
    private readonly TextBlock _status = new() { FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 4, 2, 4), Opacity = .75 };
    private readonly TextBox _search;
    private readonly StackPanel _chips = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
    private readonly StackPanel _list = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly ScrollViewer _scroll;
    private List<ClipItem> _shown = new();
    private int _filter, _selected;

    public ClipboardView(ClipboardHistoryService history, Action<ClipItem> activate, Action escape)
        : this(() => history.Items, history.Remove, item => history.TogglePin(item), () => history.Status, activate, escape, false)
    {
        Loaded += (_, _) => { history.Changed += OnHistoryChanged; OnHistoryChanged(); };
        Unloaded += (_, _) => history.Changed -= OnHistoryChanged;
        var options = new Button { Content = L.T("Gizlilik ve sınırlar"), Style = (Style)Application.Current.FindResource("PanelButton"), HorizontalAlignment = HorizontalAlignment.Right };
        options.Click += (_, _) => ClipboardSettingsWindow.Open(history);
        ((StackPanel)Content).Children.Insert(1, options);
    }
    private void OnHistoryChanged() => Update(_selected);

    internal ClipboardView(List<ClipItem> samples, Action<ClipItem> activate, Action escape)
        : this(() => samples.OrderByDescending(item => item.Pinned).ToList(), item => samples.Remove(item),
            item => item.Pinned = !item.Pinned, () => "Örnek veriler · gerçek pano ve kayıt dosyası değişmez.", activate, escape, true) { }

    private ClipboardView(Func<IReadOnlyList<ClipItem>> items, Action<ClipItem> remove, Action<ClipItem> pin, Func<string> status,
        Action<ClipItem> activate, Action escape, bool isPractice)
    {
        _items = items;
        _remove = remove;
        _activate = activate;
        _escape = escape;
        _pin = pin; _statusText = status;
        Width = Math.Min(580, Math.Max(260, SystemParameters.WorkArea.Width - 48));

        _search = new TextBox { Style = (Style)Application.Current.FindResource("CardTextBox"), FontSize = 16, MaxLength = 100 };
        _scroll = new ScrollViewer { Content = _list, MaxHeight = Math.Min(380, Math.Max(80, SystemParameters.WorkArea.Height * .84 - 180)), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = isPractice ? L.T("Örnek pano  ·  Tab: tür  ·  Ctrl+P: sabitle") :
                L.T("Pano geçmişi  ·  Enter: yapıştır  ·  Tab: tür  ·  Ctrl+P: sabitle  ·  Ctrl+D: sil  ·  Esc: kapat"),
            FontSize = 11, Opacity = 0.6, Margin = new Thickness(2, 0, 0, 6),
        });
        panel.Children.Add(_search);
        panel.Children.Add(_status);
        panel.Children.Add(_chips);
        panel.Children.Add(_scroll);
        Content = panel;

        _search.TextChanged += (_, _) => Update();
        PreviewKeyDown += OnKey;
        Loaded += (_, _) => Update();
        Update();
    }

    /// <summary>Arama kutusuna odaklanır (görünüm açıldığında).</summary>
    public void FocusSearch() => _search.Focus();

    private void Update(int keepSelected = 0)
    {
        _status.Text = _statusText();
        var query = _search.Text.Trim();
        var kind = Filters[_filter].Kind;
        _shown = _items()
            .Where(i => kind is null || i.Kind == kind)
            .Where(i => query.Length == 0 || (i.Kind != ClipKind.Image && i.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase)))
            .ToList();

        BuildChips();
        _list.Children.Clear();
        if (_shown.Count == 0)
            _list.Children.Add(new TextBlock
            {
                Text = query.Length == 0 && kind is null ? L.T("Henüz bir şey kopyalanmadı.") : L.T("Eşleşen kayıt yok."),
                Opacity = 0.6, Margin = new Thickness(8),
            });

        for (int i = 0; i < _shown.Count; i++) _list.Children.Add(Row(_shown[i], i));
        Select(Math.Min(keepSelected, _shown.Count - 1));
    }

    private void BuildChips()
    {
        _chips.Children.Clear();
        for (int i = 0; i < Filters.Length; i++)
        {
            var index = i;
            var chip = new Border
            {
                CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 3, 11, 3), Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                Background = i == _filter ? (Brush)Application.Current.FindResource("Accent") : (Brush)Application.Current.FindResource("SubtleFill"),
                Child = new TextBlock { Text = Filters[i].Name, FontSize = 12, Foreground = i == _filter ? Brushes.Black : ThemeService.Ink },
            };
            chip.MouseLeftButtonUp += (_, _) =>
            {
                _filter = index;
                Update();
                _search.Focus();
            };
            _chips.Children.Add(chip);
        }
    }

    private FrameworkElement Row(ClipItem item, int index)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        FrameworkElement lead = item.Kind == ClipKind.Image
            ? new Image { Source = item.Image, Width = 56, Height = 40, Stretch = Stretch.UniformToFill, Margin = new Thickness(0, 0, 10, 0) }
            : Glyph(item.Kind == ClipKind.Link ? "" : "", 15, new Thickness(2, 0, 12, 0), 0.7);
        lead.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(lead);

        string label = item.Kind == ClipKind.Image
            ? L.F($"Resim  {item.Image!.PixelWidth}×{item.Image.PixelHeight}")
            : Preview(item.Text);
        var text = new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (item.Kind == ClipKind.Link) text.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var age = new TextBlock { Text = item.Age, FontSize = 11, Opacity = 0.55, Margin = new Thickness(10, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(age, 2);
        grid.Children.Add(age);

        var pin = SmallButton(item.Pinned ? "" : "", item.Pinned ? L.T("Sabitlemeyi kaldır") : L.T("Sabitle"));
        if (item.Pinned) pin.SetResourceReference(Control.ForegroundProperty, "Accent");
        pin.Click += (_, _) =>
        {
            _pin(item);
            Update(index);
        };
        Grid.SetColumn(pin, 3);
        grid.Children.Add(pin);

        var delete = SmallButton("", L.T("Sil"));
        delete.Click += (_, _) =>
        {
            _remove(item);
            Update(index);
        };
        Grid.SetColumn(delete, 4);
        grid.Children.Add(delete);

        var row = new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 6, 6, 6), Cursor = Cursors.Hand, Child = grid,
            Background = Brushes.Transparent,
        };
        row.MouseEnter += (_, _) => Select(index);
        row.MouseLeftButtonUp += (_, _) => Paste(index);
        return row;
    }

    private static string Preview(string text)
    {
        var flat = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length > 200 ? flat[..200] : flat;
    }

    private static TextBlock Glyph(string glyph, double size, Thickness margin, double opacity) => new()
    {
        Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = size, Margin = margin, Opacity = opacity,
    };

    private static Button SmallButton(string glyph, string tip)
    {
        var button = new Button { Content = glyph, ToolTip = tip, Style = (Style)Application.Current.FindResource("IconButton"), Width = 28, Height = 28, FontSize = 13 };
        System.Windows.Automation.AutomationProperties.SetName(button, tip); return button;
    }

    private void Select(int index)
    {
        if (_shown.Count == 0) return;
        _selected = (index + _shown.Count) % _shown.Count;
        for (int i = 0; i < _list.Children.Count; i++)
            ((Border)_list.Children[i]).Background = i == _selected
                ? (Brush)Application.Current.FindResource("SubtleFill")
                : Brushes.Transparent;
        ((FrameworkElement)_list.Children[_selected]).BringIntoView();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        switch (e.Key)
        {
            case Key.Escape: _escape(); break;
            case Key.Down: Select(_selected + 1); break;
            case Key.Up: Select(_selected - 1); break;
            case Key.Enter: Paste(_selected); break;
            case Key.Tab:
                _filter = (_filter + (Keyboard.Modifiers == ModifierKeys.Shift ? Filters.Length - 1 : 1)) % Filters.Length;
                Update();
                break;
            case Key.P when ctrl && _selected < _shown.Count:
                _pin(_shown[_selected]);
                Update(_selected);
                break;
            case Key.D when ctrl && _selected < _shown.Count:
                _remove(_shown[_selected]);
                Update(_selected);
                break;
            default: return;
        }
        e.Handled = true;
    }

    private void Paste(int index)
    {
        if (index >= 0 && index < _shown.Count) _activate(_shown[index]);
    }
}

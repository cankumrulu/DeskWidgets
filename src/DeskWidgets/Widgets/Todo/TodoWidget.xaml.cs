using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.Todo;

public partial class TodoWidget : WidgetBase
{
    private sealed class TodoItem
    {
        public string Text { get; set; } = "";
        public bool Done { get; set; }
    }

    private List<TodoItem> _items = new();

    public TodoWidget()
    {
        InitializeComponent();
        InputBox.TextChanged += (_, _) =>
            Hint.Visibility = InputBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        InputBox.KeyDown += (_, e) =>
        {
            var text = InputBox.Text.Trim();
            if (e.Key != Key.Enter || text.Length == 0) return;
            InputBox.Clear();
            AddItem(text);
        };
    }

    public override void OnStart()
    {
        try
        {
            _items = JsonSerializer.Deserialize<List<TodoItem>>(GetSetting("items", "[]")) ?? new();
        }
        catch (JsonException ex)
        {
            Logger.Error("Yapılacaklar listesi okunamadı", ex);
        }
        Render();
    }

    public void AddItem(string text)
    {
        _items.Add(new TodoItem { Text = text });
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
        // Bitenler alta insin.
        foreach (var item in _items.OrderBy(i => i.Done))
        {
            var label = new TextBlock
            {
                Text = item.Text,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (System.Windows.Media.Brush)FindResource(item.Done ? "TextSecondary" : "TextPrimary"),
                TextDecorations = item.Done ? TextDecorations.Strikethrough : null,
            };
            var check = new CheckBox { Content = label, IsChecked = item.Done, VerticalContentAlignment = VerticalAlignment.Center };
            check.Click += (_, _) =>
            {
                item.Done = check.IsChecked == true;
                Changed();
            };

            var delete = new Button
            {
                Style = (Style)FindResource("IconButton"),
                Content = "",
                FontSize = 10,
                Width = 24,
                Height = 24,
                ToolTip = L.T("Sil"),
            };
            delete.Click += (_, _) =>
            {
                _items.Remove(item);
                Changed();
            };

            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            DockPanel.SetDock(delete, Dock.Right);
            row.Children.Add(delete);
            row.Children.Add(check);
            ItemsPanel.Children.Add(row);
        }

        int open = _items.Count(i => !i.Done);
        CountText.Text = _items.Count == 0 ? "" : open == 0 ? L.T("Hepsi bitti ✓") : L.F($"{open} görev kaldı");
    }

    public override IEnumerable<MenuItem> GetMenuItems()
    {
        var clear = new MenuItem { Header = L.T("Tamamlananları temizle") };
        clear.Click += (_, _) =>
        {
            _items.RemoveAll(i => i.Done);
            Changed();
        };
        yield return clear;
    }
}

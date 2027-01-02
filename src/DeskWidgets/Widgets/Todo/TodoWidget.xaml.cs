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
        public DateTime? Due { get; set; }
    }

    /// <summary>Görevin hatırlatıcısını değiştirir: eskisini kaldırır, yenisini ekler.</summary>
    internal Action<Reminder?, Reminder?>? Remind;

    /// <summary>Bitmemiş ve zamanı gelmemiş görevin hatırlatıcısı.</summary>
    private static Reminder? ReminderOf(TodoItem item) =>
        item is { Done: false, Due: { } due } && due > DateTime.Now ? new Reminder(due, item.Text) : null;

    /// <summary>Görevi değiştirir ve hatırlatıcısını buna göre günceller.</summary>
    private void Update(TodoItem item, Action change)
    {
        var before = ReminderOf(item);
        change();
        var after = _items.Contains(item) ? ReminderOf(item) : null;
        if (before != after) Remind?.Invoke(before, after);
        Changed();
    }

    private Button DueButton(TodoItem item)
    {
        var button = new Button
        {
            Style = (Style)FindResource("IconButton"), Content = "\uE787", FontSize = 11, Width = 24, Height = 24, ToolTip = L.T("Tarih ver"),
        };
        if (item.Due is not null) button.SetResourceReference(ForegroundProperty, "Accent");
        button.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = button };
            void Add(string title, Func<DateTime?> when)
            {
                var entry = new MenuItem { Header = L.T(title) };
                entry.Click += (_, _) => { if (when() is { } due) Update(item, () => item.Due = due); };
                menu.Items.Add(entry);
            }
            var today = DateTime.Today;
            if (today.AddHours(18) > DateTime.Now) Add("Bugün 18:00", () => today.AddHours(18));
            Add("Yarın 09:00", () => today.AddDays(1).AddHours(9));
            Add("Gelecek hafta", () => today.AddDays(7).AddHours(9));
            Add("Başka bir zaman…", () => TimeInput.Parse(InputDialog.Show(Window.GetWindow(this), L.T("Görev zamanı"),
                L.T("Ne zaman? (gg.aa ss:dd ya da ss:dd)"), ""), DateTime.Now));
            if (item.Due is not null)
            {
                var clear = new MenuItem { Header = L.T("Tarihi kaldır") };
                clear.Click += (_, _) => Update(item, () => item.Due = null);
                menu.Items.Add(clear);
            }
            menu.IsOpen = true;
        };
        return button;
    }

    private List<TodoItem> _items = new();
    private TodoItem? _justToggled;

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
                Text = item.Due is { } due ? $"{item.Text}\n{due.ToString("d MMM HH:mm", L.Culture)}" : item.Text,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (System.Windows.Media.Brush)FindResource(item.Done ? "TextSecondary" : "TextPrimary"),
                TextDecorations = item.Done ? TextDecorations.Strikethrough : null,
            };
            var check = new CheckBox
            {
                Content = label, IsChecked = item.Done, VerticalContentAlignment = VerticalAlignment.Center,
                Style = (Style)FindResource("RoundCheck"),
            };
            check.Click += (_, _) =>
            {
                _justToggled = item;
                Update(item, () => item.Done = check.IsChecked == true);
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
            delete.Click += (_, _) => Update(item, () => _items.Remove(item));

            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            DockPanel.SetDock(delete, Dock.Right);
            row.Children.Add(delete);
            var date = DueButton(item);
            DockPanel.SetDock(date, Dock.Right);
            row.Children.Add(date);
            row.Children.Add(check);
            ItemsPanel.Children.Add(row);
            if (item == _justToggled && SystemParameters.ClientAreaAnimation)
                row.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(.25, 1, TimeSpan.FromMilliseconds(260))
                    { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
        }

        _justToggled = null;
        CountText.Text = _items.Count == 0 ? "" : $"{_items.Count(i => i.Done)}/{_items.Count}";
    }

    public override IEnumerable<MenuItem> GetMenuItems()
    {
        var clear = new MenuItem { Header = L.T("Tamamlananları temizle") };
        clear.Click += (_, _) =>
        {
            // Bitenlerin hatırlatıcısı işaretlenirken kaldırıldı.
            _items.RemoveAll(i => i.Done);
            Changed();
        };
        yield return clear;
    }
}

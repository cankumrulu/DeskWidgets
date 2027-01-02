using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DeskWidgets.Docking;

namespace DeskWidgets.Core;

/// <summary>Sabitlenenlerin altındaki "Tümü" bölümü: kategori kartları ya da liste.</summary>
public sealed partial class StartPanel
{
    private string? _category;

    /// <summary>Henüz ikonu istenmemiş yuvalar; yalnızca görünür alana girince yüklenir.</summary>
    private readonly List<(Border Holder, string Name, double Size)> _lazy = new();

    private Border LazyIcon(string id, double size)
    {
        var holder = new Border { Width = size, Height = size, Margin = new Thickness(1) };
        _lazy.Add((holder, IconName(id), size));
        return holder;
    }

    private ScrollViewer LazyScroll(FrameworkElement child)
    {
        var scroll = Scroll(child);
        scroll.ScrollChanged += (_, _) => LoadVisibleIcons(scroll);
        scroll.Loaded += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => LoadVisibleIcons(scroll));
        return scroll;
    }

    private void LoadVisibleIcons(ScrollViewer scroll)
    {
        if (_closing || scroll.ViewportHeight <= 0) return;
        var ready = _lazy.Where(item => item.Holder.IsVisible && item.Holder.IsDescendantOf(scroll)
            && item.Holder.TranslatePoint(new Point(), scroll).Y is var top
            && top < scroll.ViewportHeight + 120 && top > -120 - item.Size).ToList();
        if (ready.Count == 0) return;
        foreach (var item in ready) _lazy.Remove(item);
        var waiting = ready.GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.OrdinalIgnoreCase);
        ShellIcon.LoadInBackground(waiting.Keys.ToList(), (name, source) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (_closing) return;
            foreach (var item in waiting[name]) item.Holder.Child = Picture(source, item.Size);
        }));
    }

    private IEnumerable<FrameworkElement> AllSection()
    {
        if (Look.AllView == 2) yield break;
        Button View(string text, int value)
        {
            var link = Link(L.T(text), () => SetLook(look => look.AllView = value));
            ((TextBlock)link.Content).FontWeight = Look.AllView == value ? FontWeights.Bold : FontWeights.Normal;
            return link;
        }
        yield return Header(L.T("Tümü"), View("Kategori", 0), View("Liste", 1));
        var apps = _apps.Where(app => !IsHidden(app.Id)).ToList();
        if (apps.Count == 0)
        {
            yield return Hint(L.T("Uygulamalar okunuyor…"));
            yield break;
        }
        if (Look.AllView == 1)
        {
            yield return AppRows(apps.OrderBy(a => a.Name, StringComparer.Create(Tr, true)), 2);
            yield break;
        }
        var grid = new UniformGrid { Columns = 3 };
        foreach (var (name, members) in AppCategories.Group(apps))
        {
            var icons = new UniformGrid { Columns = 2, Rows = 2, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var app in AppCategories.Preview(members, 4, DateTime.Now)) icons.Children.Add(LazyIcon(app.Id, 30));
            var stack = new StackPanel();
            stack.Children.Add(new Border { Child = icons, Height = 70, Padding = new Thickness(0, 3, 0, 3) });
            stack.Children.Add(new TextBlock
            {
                Text = $"{L.T(name)}  ›", FontSize = 11.5, TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
            });
            var button = new Button
            {
                Content = stack, Style = FlatStyle, Padding = new Thickness(6), Margin = new Thickness(3),
                ToolTip = $"{L.T(name)} · {members.Count}", HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = ThemeService.Tone("#12FFFFFF"),
            };
            button.Click += (_, _) => { _category = name; Render(); };
            grid.Children.Add(button);
        }
        yield return grid;
    }

    private FrameworkElement AppRows(IEnumerable<InstalledApp> apps, int columns)
    {
        var list = new UniformGrid { Columns = columns };
        foreach (var app in apps)
        {
            var item = new DockItem(app.Name, app.Id);
            var row = Row(app.Name, "", LazyIcon(app.Id, 24), () => Run(() => Launch(app.Id)));
            row.ToolTip = app.Name;
            row.ContextMenu = Menu(item);
            list.Children.Add(row);
        }
        return list;
    }

    private FrameworkElement CategoryView(string category)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        panel.Children.Add(Header(L.T(category), Link(L.T("‹  Geri"), () => { _category = null; Render(); })));
        var members = AppCategories.Group(_apps.Where(app => !IsHidden(app.Id))).FirstOrDefault(g => g.Name == category).Apps;
        if (members is { Count: > 0 })
        {
            var rows = AppRows(members, 2);
            _first = ((Panel)rows).Children[0];
            panel.Children.Add(rows);
        }
        return LazyScroll(panel);
    }
}

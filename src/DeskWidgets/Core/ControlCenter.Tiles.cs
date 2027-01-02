using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DeskWidgets.Core;

public static partial class ControlCenter
{
    /// <summary>Kayıtlı sıradaki kimlikler önce, sonradan eklenen yeni düğmeler varsayılan yerleriyle sonda.</summary>
    internal static List<string> Arrange(IReadOnlyList<string> available, IReadOnlyList<string> saved) =>
        saved.Where(available.Contains).Concat(available.Except(saved)).Distinct().ToList();

    /// <summary>
    /// Hızlı işlem kutuları: sıra ve gizlenenler dile bağlı olmayan kimliklerle saklanır.
    /// Düzenleme açıkken tıklama işlem yapmaz; sürüklemek taşır, tıklamak gizler ya da geri getirir.
    /// </summary>
    internal sealed class TileBoard
    {
        private readonly AppSettings _settings;
        private readonly Action _save;
        private readonly List<string> _defaults = new();
        private readonly Dictionary<string, Button> _tiles = new();
        private readonly HashSet<string> _unavailable = new();
        private Point _start;
        private bool _dragging;

        internal TileBoard(AppSettings settings, Action save)
        {
            _settings = settings;
            _save = save;
        }

        internal UniformGrid Grid { get; } = new() { Columns = 4 };
        internal bool Editing { get; private set; }
        internal IReadOnlyList<string> Order => Arrange(_defaults, _settings.ControlOrder);

        internal void Add(string id, Button tile)
        {
            _defaults.Add(id);
            _tiles[id] = tile;
            tile.PreviewMouseLeftButtonDown += (_, e) =>
            {
                _start = e.GetPosition(Grid);
                _dragging = false;
            };
            tile.PreviewMouseMove += (_, e) =>
            {
                if (!Editing || _dragging || e.LeftButton != MouseButtonState.Pressed) return;
                var moved = e.GetPosition(Grid) - _start;
                if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                _dragging = true;
                tile.Opacity = .6;
            };
            tile.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (!Editing) return;
                e.Handled = true;
                tile.ReleaseMouseCapture();
                if (!_dragging) Toggle(id);
                else if (TileAt(e.GetPosition(Grid)) is { } target) Move(id, target);
                else Show();
                _dragging = false;
            };
            // Klavye ile: Enter/Boşluk gizler, sol-sağ ok yer değiştirir.
            tile.PreviewKeyDown += (_, e) =>
            {
                if (!Editing) return;
                if (e.Key is Key.Enter or Key.Space) Toggle(id);
                else if (e.Key is Key.Left or Key.Right)
                {
                    var visible = Order.Where(k => !_unavailable.Contains(k)).ToList();
                    int next = visible.IndexOf(id) + (e.Key == Key.Left ? -1 : 1);
                    if (next >= 0 && next < visible.Count) Move(id, visible[next]);
                    tile.Focus();
                }
                else return;
                e.Handled = true;
            };
        }

        /// <summary>Donanımı olmayan düğme (telsiz yok) düzenlemede de görünmez.</summary>
        internal void Unavailable(string id)
        {
            _unavailable.Add(id);
            Show();
        }

        internal void SetEditing(bool on)
        {
            Editing = on;
            Show();
        }

        internal void Toggle(string id)
        {
            if (!_settings.HiddenControls.Remove(id)) _settings.HiddenControls.Add(id);
            _save();
            Show();
        }

        internal void Move(string id, string target)
        {
            var order = Order.ToList();
            int to = order.IndexOf(target);
            if (id != target && to >= 0 && order.Remove(id))
            {
                order.Insert(to, id);
                // Bu bilgisayarda görünmeyen düğmelerin kaydı korunur.
                _settings.ControlOrder = order.Concat(_settings.ControlOrder.Except(order)).ToList();
                _save();
            }
            Show();
        }

        internal void Reset()
        {
            _settings.ControlOrder.Clear();
            _settings.HiddenControls.Clear();
            _save();
            Show();
        }

        internal void Show()
        {
            var wanted = Order.Select(id => _tiles[id]).ToList();
            // Yalnızca sıra değiştiyse yeniden dizilir; klavye odağı boş yere kaybolmaz.
            if (!Grid.Children.Cast<Button>().SequenceEqual(wanted))
            {
                Grid.Children.Clear();
                foreach (var tile in wanted) Grid.Children.Add(tile);
            }
            foreach (var (id, tile) in _tiles)
            {
                bool hidden = _settings.HiddenControls.Contains(id);
                tile.Visibility = _unavailable.Contains(id) || hidden && !Editing ? Visibility.Collapsed : Visibility.Visible;
                tile.Opacity = hidden ? .35 : 1;
            }
        }

        private string? TileAt(Point point) => _tiles.FirstOrDefault(pair => pair.Value.IsVisible
            && new Rect(pair.Value.TranslatePoint(default, Grid), pair.Value.RenderSize).Contains(point)).Key;

        /// <summary>Kutuların altındaki "Düzenle / Bitti" ve "Varsayılan" satırı.</summary>
        internal FrameworkElement Footer()
        {
            var hint = new TextBlock
            {
                Text = L.T("Sürükle: sırala · Tıkla: gizle ya da göster"), FontSize = 10.5, Opacity = .65,
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 6, 0), Visibility = Visibility.Collapsed,
            };
            Button Link(string text)
            {
                var button = new Button
                {
                    Style = (Style)Application.Current.FindResource("BarButton"), Content = L.T(text),
                    FontSize = 11, Focusable = true, Padding = new Thickness(8, 2, 8, 2),
                };
                System.Windows.Controls.DockPanel.SetDock(button, System.Windows.Controls.Dock.Right);
                return button;
            }
            var edit = Link("Düzenle");
            var reset = Link("Varsayılan");
            reset.Visibility = Visibility.Collapsed;
            edit.Click += (_, _) =>
            {
                SetEditing(!Editing);
                edit.Content = L.T(Editing ? "Bitti" : "Düzenle");
                reset.Visibility = hint.Visibility = Editing ? Visibility.Visible : Visibility.Collapsed;
            };
            reset.Click += (_, _) => Reset();
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 0) };
            row.Children.Add(edit);
            row.Children.Add(reset);
            row.Children.Add(hint);
            return row;
        }
    }
}

using System.Windows;

namespace DeskWidgets.Core;

/// <summary>
/// Widget'ları ekrana göre dizer: soldakiler sol kenardan, sağdakiler sağ kenardan sütunlar halinde.
/// Ölçüler mantıksal birimdir; böylece her çözünürlük ve ölçekte aynı kural işler.
/// </summary>
internal static class WidgetLayout
{
    private const double Margin = WidgetWindow.ShadowMargin;

    /// <summary>Kartların görünen kısımları üst üste biniyor ya da ekran dışında kalıyor mu.</summary>
    internal static bool NeedsArrange(Rect area, IReadOnlyList<Rect> items)
    {
        var cards = items.Select(r => new Rect(r.X + Margin, r.Y + Margin,
            Math.Max(0, r.Width - 2 * Margin), Math.Max(0, r.Height - 2 * Margin))).ToList();
        for (int i = 0; i < cards.Count; i++)
        {
            if (cards[i].Right > area.Right + 1 || cards[i].Left < area.Left - 1 || cards[i].Bottom > area.Bottom + 1) return true;
            for (int j = i + 1; j < cards.Count; j++)
            {
                var shared = Rect.Intersect(cards[i], cards[j]);
                if (!shared.IsEmpty && shared.Width > 2 && shared.Height > 2) return true;
            }
        }
        return false;
    }

    /// <summary>Her kutunun yeni sol üst köşesi; sıra girişle aynıdır. Engellerin üstünde durulur.</summary>
    internal static Point[] Arrange(Rect area, IReadOnlyList<Rect> items, IReadOnlyList<Rect>? obstacles = null)
    {
        var result = new Point[items.Count];
        double middle = area.Left + area.Width / 2;
        var order = Enumerable.Range(0, items.Count).OrderBy(i => items[i].Top).ThenBy(i => items[i].Left).ToList();
        foreach (bool left in new[] { true, false })
        {
            double edge = left ? area.Left : area.Right, top = area.Top, columnWidth = 0;
            foreach (int i in order.Where(i => (items[i].Left + items[i].Width / 2 < middle) == left))
            {
                var size = items[i].Size;
                double X() => left ? edge : edge - size.Width;
                double Floor() => (obstacles ?? Array.Empty<Rect>())
                    .Where(o => o.Left < X() + size.Width && o.Right > X() && o.Bottom > top)
                    .Select(o => o.Top + Margin).Append(area.Bottom).Min();
                if (top > area.Top && top + size.Height > Floor())
                {
                    edge += (left ? 1 : -1) * (columnWidth - Margin);
                    top = area.Top;
                    columnWidth = 0;
                }
                result[i] = new Point(Math.Clamp(X(), area.Left, Math.Max(area.Left, area.Right - size.Width)), top);
                top += size.Height - Margin; // Gölge payları üst üste binsin.
                columnWidth = Math.Max(columnWidth, size.Width);
            }
        }
        return result;
    }
}

namespace DeskWidgets.Core;

internal sealed record BarWidth(string Key, double Width);
internal static class TopBarOverflowPolicy
{
    // Önce bilgi/ikincil araçlar taşınır. Menü, açık uygulama ve saat en uzun süre korunur.
    private static readonly string[] Order = { "title", "media", "tools", "download", "screen", "weather", "reminder", "load", "battery", "volume", "panel", "command", "claude", "codex", "control", "clock" };
    public static IReadOnlySet<string> Fit(double available, double fixedWidth, IReadOnlyList<BarWidth> items, double overflowWidth, IReadOnlyCollection<string>? pinned = null)
    {
        var hidden = new HashSet<string>(StringComparer.Ordinal);
        double total = fixedWidth + items.Sum(item => item.Width);
        if (total <= available) return hidden;
        total += overflowWidth;
        foreach (string key in Order.Concat(items.Select(item => item.Key)).Distinct().OrderBy(k => pinned?.Contains(k) == true))
        {
            var item = items.FirstOrDefault(item => item.Key == key);
            if (item is null) continue;
            hidden.Add(key); total -= item.Width;
            if (total <= available) break;
        }
        return hidden;
    }
}

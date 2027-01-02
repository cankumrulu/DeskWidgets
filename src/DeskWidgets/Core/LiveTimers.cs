namespace DeskWidgets.Core;

/// <summary>Çalışan geri sayımlar (zamanlayıcı widget'ı, odak süresi, hızlı zamanlayıcı); üst çubuk bunları gösterir.</summary>
internal static class LiveTimers
{
    internal sealed record Countdown(string Title, DateTime End, TimeSpan Total);

    private static readonly Dictionary<object, Countdown> Running = new();

    internal static void Set(object owner, string title, TimeSpan left, TimeSpan total) =>
        Running[owner] = new Countdown(title, DateTime.Now + left, total);

    internal static void Remove(object owner) => Running.Remove(owner);

    private const string QuickSuffix = " dakika doldu";

    /// <summary>Hızlı zamanlayıcının hatırlatıcı metni; <see cref="Restore"/> bunu geri okur.</summary>
    internal static string QuickText(int minutes) => minutes + QuickSuffix;

    internal static void SetQuick(int minutes, TimeSpan left) =>
        Set($"quick{minutes}", L.T("Hızlı zamanlayıcı"), left, TimeSpan.FromMinutes(minutes));

    /// <summary>Uygulama yeniden başlayınca bekleyen hızlı zamanlayıcıların halkasını hatırlatıcılardan geri kurar.</summary>
    internal static void Restore(IEnumerable<Reminder> reminders, DateTime now)
    {
        foreach (var reminder in reminders)
        {
            if (!reminder.Text.EndsWith(QuickSuffix, StringComparison.Ordinal) ||
                !int.TryParse(reminder.Text[..^QuickSuffix.Length], out var minutes)) continue;
            var left = reminder.When - now;
            if (left > TimeSpan.Zero && left <= TimeSpan.FromMinutes(minutes)) SetQuick(minutes, left);
        }
    }

    /// <summary>En önce bitecek geri sayım; süresi dolanlar listeden düşer.</summary>
    internal static Countdown? Next(DateTime now)
    {
        if (Running.Count == 0) return null;
        foreach (var owner in Running.Where(p => p.Value.End <= now).Select(p => p.Key).ToList()) Running.Remove(owner);
        return Running.Values.OrderBy(c => c.End).FirstOrDefault();
    }

    /// <summary>Balonun içine sığan kalan süre: son dakikada saniye, sonrasında dakika.</summary>
    internal static string Short(TimeSpan left) =>
        left.TotalSeconds <= 60 ? $"{Math.Ceiling(left.TotalSeconds):0}" : left.TotalMinutes < 100 ? $"{Math.Ceiling(left.TotalMinutes):0}" : $"{Math.Floor(left.TotalHours):0}s";
}

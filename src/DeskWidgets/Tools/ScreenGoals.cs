namespace DeskWidgets.Tools;

/// <summary>Uygulama başına günlük süre hedefi: aşılınca o gün bir kez haber verilir, hiçbir şey engellenmez.
/// Hedef dosya adıyla tutulur (güncellenince sürümlü klasörü değişen program yine tanınsın).</summary>
public static class ScreenGoals
{
    private static readonly int[] Steps = { 0, 30, 60, 120, 180, 240 };

    public static string Key(string exe) => Path.GetFileName(exe).ToLowerInvariant();

    public static int Minutes(Dictionary<string, int> goals, string exe) => goals.GetValueOrDefault(Key(exe));

    /// <summary>Sıradaki hedef: yok → 30 dk → 1 → 2 → 3 → 4 saat → yok.</summary>
    public static void Cycle(Dictionary<string, int> goals, string exe)
    {
        int next = Steps.FirstOrDefault(step => step > Minutes(goals, exe));
        if (next == 0) goals.Remove(Key(exe));
        else goals[Key(exe)] = next;
    }

    /// <summary>Hedef bugün ilk kez aşıldıysa uyarılacak toplam saniyeyi verir, değilse null.</summary>
    public static int? Crossed(Dictionary<string, int> goals, List<string> warned, ScreenDay today, DateTime date, string exe)
    {
        int minutes = Minutes(goals, exe);
        if (minutes <= 0) return null;
        var key = Key(exe);
        int seconds = today.Apps.Where(p => Key(p.Key) == key).Sum(p => p.Value);
        var mark = $"{ScreenTime.DayKey(date)}|{key}";
        if (seconds < minutes * 60 || warned.Contains(mark)) return null;
        warned.RemoveAll(w => !w.StartsWith(ScreenTime.DayKey(date), StringComparison.Ordinal));
        warned.Add(mark);
        return seconds;
    }
}

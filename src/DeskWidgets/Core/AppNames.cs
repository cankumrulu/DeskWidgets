namespace DeskWidgets.Core;

/// <summary>Uygulama adlarını kullanıcıya gösterilecek hale getirir: uzantı ve teknik ekler atılır.</summary>
public static class AppNames
{
    // "Node.js" ya da "Paint.NET" bozulmasın diye her noktalı son değil, yalnızca bunlar atılır.
    private static readonly string[] Endings =
    {
        ".exe", ".lnk", ".url", ".bat", ".cmd", ".msc", ".appref-ms", ".root",
        " User Interface", " Internet Browser", " tarayıcı",
    };

    public static string Clean(string name)
    {
        var result = name.Trim();
        while (Endings.FirstOrDefault(e => result.Length > e.Length && result.EndsWith(e, StringComparison.OrdinalIgnoreCase)) is { } ending)
            result = result[..^ending.Length].TrimEnd();
        return result;
    }

    private static readonly Dictionary<string, string> Shorter = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Visual Studio Code"] = "VS Code", ["Google Chrome"] = "Chrome", ["Microsoft Edge"] = "Edge",
        ["Windows PowerShell"] = "PowerShell", ["Microsoft Teams"] = "Teams", ["OMEN Gaming Hub"] = "OMEN Hub",
    };

    /// <summary>Dar karoya sığsın diye bilinen uzun adların kısası.</summary>
    public static string Short(string name) => Shorter.GetValueOrDefault(name, name);

    /// <summary>
    /// "X Launcher" adını, <paramref name="known"/> içinde "X" de varsa "X" yapar: aynı uygulamanın başlatıcısıdır.
    /// "Minecraft Launcher" gibi tek başına duran adlar değişmez.
    /// </summary>
    public static string Merge(string name, IReadOnlySet<string> known)
    {
        const string launcher = " Launcher";
        return name.EndsWith(launcher, StringComparison.OrdinalIgnoreCase) && known.Contains(name[..^launcher.Length])
            ? name[..^launcher.Length]
            : name;
    }
}

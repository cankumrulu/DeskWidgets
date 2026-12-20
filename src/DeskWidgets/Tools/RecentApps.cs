using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>"Son eklenenler": Başlat menüsüne yeni eklenen kısayollardan. Yalnızca okunur.</summary>
public static class RecentApps
{
    public static IReadOnlyList<InstalledApp> Get(IReadOnlyList<InstalledApp> apps, int count)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var links = new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs }
            .Select(Environment.GetFolderPath)
            .Where(Directory.Exists)
            .SelectMany(folder => new DirectoryInfo(folder).EnumerateFiles("*.lnk", options))
            .Select(f => (Name: Path.GetFileNameWithoutExtension(f.Name), Created: f.CreationTime));
        return Pick(links, apps, DateTime.Now, count);
    }

    /// <summary>Son iki haftada eklenen ve uygulama listesinde karşılığı olanlar, en yeniden eskiye.</summary>
    public static IReadOnlyList<InstalledApp> Pick(IEnumerable<(string Name, DateTime Created)> links, IReadOnlyList<InstalledApp> apps, DateTime now, int count) =>
        links.Where(l => l.Created > now.AddDays(-14))
            .OrderByDescending(l => l.Created)
            .Select(l => apps.FirstOrDefault(a => a.Name.Equals(AppNames.Clean(l.Name), StringComparison.OrdinalIgnoreCase)))
            .Where(a => a is not null)
            .Select(a => a!)
            .Distinct()
            .Take(count)
            .ToList();
}

using System.Text.Json;

namespace DeskWidgets.Core;

/// <summary>
/// Aramadaki uygulama sıralaması için yerel kayıt: yalnızca uygulama kimliği, açılış sayısı ve son açılış.
/// Aranan metin saklanmaz. En fazla <see cref="Limit"/> uygulama tutulur; ayarlardan kapatılıp sıfırlanabilir.
/// </summary>
internal static class AppLearning
{
    internal const int Limit = 200;

    internal sealed record Use(int Count, DateTime Last);

    private static Dictionary<string, Use>? _uses;
    private static string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskWidgets", "app-launches.json");

    /// <summary>Testler kullanıcı kaydına dokunmasın diye başka dosya verir.</summary>
    internal static void UseFile(string path) { _path = path; _uses = null; }

    private static Dictionary<string, Use> Uses
    {
        get
        {
            if (_uses != null) return _uses;
            try
            {
                if (File.Exists(_path))
                    return _uses = new(JsonSerializer.Deserialize<Dictionary<string, Use>>(File.ReadAllText(_path)) ?? new(), StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                Logger.Error("Uygulama açılış kaydı okunamadı", ex);
            }
            return _uses = new(StringComparer.OrdinalIgnoreCase);
        }
    }

    internal static void Record(string id, DateTime? at = null)
    {
        var now = at ?? DateTime.Now;
        var uses = Uses;
        uses[id] = new Use(Math.Min(1000, (uses.TryGetValue(id, out var old) ? old.Count : 0) + 1), now);
        while (uses.Count > Limit) uses.Remove(uses.MinBy(pair => pair.Value.Last).Key);
        Save();
    }

    /// <summary>Sık ve yakın zamanda açılan önde: iki haftada bir ağırlık yarıya iner.</summary>
    internal static double Score(string id, DateTime now) =>
        Uses.TryGetValue(id, out var use) ? use.Count * Math.Pow(.5, Math.Max(0, (now - use.Last).TotalDays) / 14) : 0;

    internal static void Clear()
    {
        Uses.Clear();
        Save();
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(Uses));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Error("Uygulama açılış kaydı yazılamadı", ex);
        }
    }
}

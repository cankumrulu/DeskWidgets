using System.Text.RegularExpressions;

namespace DeskWidgets.Core;

/// <summary>Uygulamaları ad ve hedef yoluna bakarak kaba kategorilere ayırır; eşleşmeyen "Diğer"e düşer.</summary>
internal static class AppCategories
{
    internal const string Other = "Diğer";

    // Sıra önemli: ilk eşleşen kazanır ("Visual Studio Code" geliştirmeye, "Ses erişimi" erişilebilirliğe).
    private static readonly (string Name, string[] Words)[] Rules =
    [
        ("Erişilebilirlik", ["büyüteç", "magnifier", "narrator", "ekran okuyucusu", "ekran klavyesi", "on-screen keyboard", "ses erişimi", "voice access", "live captions", "altyazılar", "alt yazılar", "adım kaydedicisi"]),
        ("Geliştirme", ["visual studio", "android studio", "git", "node.js", "python", "idle", "terminal", "powershell", "komut istemi", "command prompt", "postman", "wampserver", "heidisql", "docker", "notepad++", "antigravity", "ollama", "lm studio", "eclipse", "intellij", "pycharm"]),
        ("Oyunlar", ["steam", "xbox", "epic games", "game", "games", "minecraft", "bluestacks", "riot", "valorant", "roblox", "magic chess", "\\steamapps\\", "\\epic games\\", "\\riot games\\"]),
        ("İletişim", ["whatsapp", "discord", "telegram", "teams", "zoom", "skype", "mail", "gmail", "outlook", "messenger", "signal", "telefon bağlantısı", "phone link"]),
        ("İnternet", ["chrome", "edge", "firefox", "opera", "brave", "vivaldi", "tarayıcı", "teamviewer", "uzak masaüstü", "remote desktop", "anydesk"]),
        ("Tasarım ve medya", ["paint", "blender", "photoshop", "illustrator", "premiere", "figma", "gimp", "inkscape", "ekran alıntısı", "snipping", "obs studio", "davinci", "voicestudio", "clipchamp"]),
        ("Eğlence", ["spotify", "netflix", "medya", "media", "müzik", "music", "video", "vlc", "fotoğraflar", "photos", "prime", "disney", "youtube", "wallpaper engine", "kamera", "camera", "ses kaydedici"]),
        ("Üretkenlik", ["word", "excel", "powerpoint", "onenote", "access", "office", "notion", "obsidian", "not defteri", "notepad", "hesap makinesi", "calculator", "sticky notes", "acrobat", "pdf", "chatgpt", "claude", "takvim", "calendar", "saat", "power automate"]),
        ("Sistem ve araçlar", ["ayarlar", "settings", "denetim masası", "görev", "kayıt defteri", "disk", "sistem", "yönetimi", "windows", "nvidia", "amd", "razer", "hp", "omen", "samsung", "7-zip", "winrar", "driver", "furmark", "hwinfo", "gpushark", "yazdırma", "hizmetler", "olay", "performans", "kaynak", "sürücü", "java", "karakter", "tarama", "yardım", "store", "gezgini", "explorer", "çalıştır", "bileşen", "odbc", "iscsi", "güvenlik", "kurtarma", "sürücüleri"]),
    ];

    internal static readonly string[] Names = [.. Rules.Select(rule => rule.Name), Other];

    internal static string Of(InstalledApp app)
    {
        var name = Fold(app.Name);
        var target = Fold(app.Target);
        foreach (var (category, words) in Rules)
            foreach (var word in words)
                if (word.StartsWith('\\') ? target.Contains(word) : Regex.IsMatch(name, $@"(?<![\p{{L}}]){Regex.Escape(word)}(?![\p{{L}}])"))
                    return category;
        return Other;
    }

    // Türkçe büyük İ ve I aynı kurala düşsün diye ikisi de "i" sayılır.
    private static string Fold(string text) => text.Replace('İ', 'i').Replace('I', 'i').ToLowerInvariant();

    private static readonly string[] Secondary = ["help", "yardım", "uninstall", "kaldır", "manual", "about", "documentation", "website", "faq", "notes", "kılavuz"];

    /// <summary>Kategori kartındaki ikonlar: sık açılanlar önde; yardım ve kaldırma kısayolları ile aynı ailenin tekrarı geride.</summary>
    internal static IEnumerable<InstalledApp> Preview(IReadOnlyList<InstalledApp> members, int count, DateTime now)
    {
        var ordered = members.OrderByDescending(app => AppLearning.Score(app.Id, now))
            .ThenBy(app => Secondary.Any(word => Fold(app.Name).Contains(word))).ToList();
        var families = ordered.DistinctBy(app => Fold(app.Name).Split(' ')[0]).ToList();
        return families.Concat(ordered.Except(families)).Take(count);
    }

    /// <summary>Boş olmayan kategoriler, sabit sırayla; her uygulama tam bir kez yer alır.</summary>
    internal static List<(string Name, List<InstalledApp> Apps)> Group(IEnumerable<InstalledApp> apps)
    {
        var groups = apps.GroupBy(Of).ToDictionary(group => group.Key,
            group => group.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToList());
        return Names.Where(groups.ContainsKey).Select(name => (name, groups[name])).ToList();
    }
}

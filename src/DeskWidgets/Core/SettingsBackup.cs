using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DeskWidgets.Core;

internal sealed record BackupSelection(bool Dock = true, bool Widgets = true, bool Appearance = true,
    bool Shortcuts = true, bool Calendar = false, bool Personal = false)
{
    public bool Any => Dock || Widgets || Appearance || Shortcuts || Calendar || Personal;
}

internal sealed class SettingsBackupDocument
{
    public string Format { get; set; } = "DeskWidgets.SettingsBackup";
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public BackupSelection Selection { get; set; } = new();
    public Dictionary<string, JsonElement> Values { get; set; } = new();
}

/// <summary>Yalnızca izin verilen ayarları taşır. Kimlik bilgileri, geçmiş ve kullanıcı dosyaları kapsam dışıdır.</summary>
internal static class SettingsBackup
{
    internal const int MaxBytes = 8 * 1024 * 1024;
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true, MaxDepth = 32 };
    private static readonly string[] OptionalDockKeys = { "DockMagnification", "DockShowDelayMs", "DockHideDelayMs", "DockBottomGap", "DockShowRecent", "DockShowBackgroundApps" };
    private static readonly string[] DockKeys = new[] { "Dock", "DockAutoHide", "DockIconSize", "DockMonitor", "DockItems", "StartPins", "StartLook", "StartWinKey", "HideTaskbar" }.Concat(OptionalDockKeys).ToArray();
    private static readonly string[] WidgetKeys = { "Widgets", "Removed", "Profiles", "Locked", "HideOnFullscreen", "Workspaces" };
    // Eski yedeklerde bulunmaz.
    private static readonly string[] PowerKeys = { "PeripheralAlerts", "PeripheralPin", "EarbudScan", "PeripheralNames", "HiddenPeripherals", "PeripheralLow", "BatteryWarning" };
    private static readonly string[] LookKeys = new[] { "Language", "Accent", "CardColor", "BarColor", "ThemeStyle", "ThemeTone", "WallpaperPalette", "CursorLight", "GlassOpacity", "GlassShine", "Scale", "CardRadius", "FontName", "TopBar", "TopBarMonitor", "HiddenBarItems", "BarOrder", "BarPinned", "BarCustomHidden", "BarProfile", "BarUsageMode", "IslandActivities", "HiddenActivities", "ProfileLooks" }.Concat(PowerKeys).ToArray();
    private static readonly string[] CalendarKeys = { "CalendarUrls", "CalendarUrl", "CalendarAlerts" };
    private static readonly string[] OptionalPersonalKeys = { "CommandFavorites", "PersonalCommands" };
    private static readonly string[] PersonalKeys = new[] { "Shelf", "Reminders" }.Concat(OptionalPersonalKeys).ToArray();
    private static readonly HashSet<string> SafeWidgetKeys = new(StringComparer.Ordinal)
    { "showSeconds", "currency", "mode", "minutes", "showLyrics", "offsetMs", "preferSpotify", "showDetails", "shortcuts" };
    // Eski kurulumlarda kaldırılmış widget kayıtları içerikleriyle saklanmış olabilir.
    private static bool KnownWidget(string? type) => type is "usage" or "lyrics" || type is not null && WidgetRegistry.Find(type) is not null;
    internal static string DirectoryPath(string folder) => Path.Combine(folder, "backups");
    private static string PendingPath(string folder) => Path.Combine(folder, "settings-restore.pending.json");

    private static IEnumerable<string> Keys(BackupSelection selection) =>
        (selection.Dock ? DockKeys : Array.Empty<string>())
        .Concat(selection.Widgets ? WidgetKeys : Array.Empty<string>())
        .Concat(selection.Appearance ? LookKeys : Array.Empty<string>())
        .Concat(selection.Shortcuts ? new[] { "Hotkeys" } : Array.Empty<string>())
        .Concat(selection.Calendar ? CalendarKeys : Array.Empty<string>())
        .Concat(selection.Personal ? PersonalKeys : Array.Empty<string>());

    internal static SettingsBackupDocument Create(AppSettings settings, BackupSelection selection)
    {
        if (!selection.Any || selection.Personal && !selection.Widgets)
            throw new InvalidDataException(L.T("En az bir bölüm seç; kişisel içerikler için widget bölümünü de seç."));
        var clone = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings, Json), Json)!;
        if (!selection.Personal)
            foreach (var widget in clone.Widgets.Concat(clone.Removed))
                widget.Settings = widget.Settings.Where(pair => SafeWidgetKeys.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
        var element = JsonSerializer.SerializeToElement(clone, Json);
        return new SettingsBackupDocument { Selection = selection,
            Values = Keys(selection).ToDictionary(key => key, key => element.GetProperty(key).Clone()) };
    }

    internal static SettingsBackupDocument Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaxBytes) throw new InvalidDataException(L.T("Yedek dosyası çok büyük (en fazla 8 MB)."));
        var document = JsonSerializer.Deserialize<SettingsBackupDocument>(stream, Json) ?? throw new InvalidDataException(L.T("Yedek boş."));
        CheckDocument(document);
        // Eksik/null koleksiyonlar veya geçersiz değerler dosya seçilir seçilmez reddedilir.
        Merge(new AppSettings(), document, document.Selection);
        return document;
    }

    private static void CheckDocument(SettingsBackupDocument document)
    {
        if (document.Format != "DeskWidgets.SettingsBackup" || document.Version != 1 || document.Selection is null ||
            document.Values is null || !document.Selection.Any || document.Selection.Personal && !document.Selection.Widgets)
            throw new InvalidDataException(L.T("Bu dosya desteklenen bir DeskWidgets ayar yedeği değil."));
        var keys = Keys(document.Selection).ToHashSet(StringComparer.Ordinal);
        if (!keys.IsSupersetOf(document.Values.Keys) || !keys.Except(OptionalDockKeys).Except(OptionalPersonalKeys).Except(PowerKeys).Except(new[] { "Language", "Workspaces", "BarOrder", "BarPinned", "BarCustomHidden", "BarProfile", "BarUsageMode", "IslandActivities", "HiddenActivities", "ThemeStyle", "ThemeTone", "WallpaperPalette", "CursorLight", "GlassOpacity", "GlassShine" }).All(document.Values.ContainsKey))
            throw new InvalidDataException(L.T("Yedekte eksik veya desteklenmeyen ayarlar var."));
        foreach (var (key, value) in document.Values)
            if (value.ValueKind == JsonValueKind.Null && key is not ("DockItems" or "StartPins"))
                throw new InvalidDataException(L.T("Yedekte boş bir ayar var."));
    }

    internal static BackupSelection Available(BackupSelection requested, BackupSelection stored) => new(
        requested.Dock && stored.Dock, requested.Widgets && stored.Widgets,
        requested.Appearance && stored.Appearance, requested.Shortcuts && stored.Shortcuts,
        requested.Calendar && stored.Calendar, requested.Personal && stored.Personal && requested.Widgets && stored.Widgets);

    internal static AppSettings Merge(AppSettings current, SettingsBackupDocument document, BackupSelection requested)
    {
        CheckDocument(document);
        var selection = Available(requested, document.Selection);
        if (!selection.Any) throw new InvalidDataException(L.T("Bu yedekte seçtiğin bölümler yok."));
        var node = JsonSerializer.SerializeToNode(current, Json)!.AsObject();
        foreach (var key in Keys(selection))
            if (document.Values.TryGetValue(key, out var value)) node[key] = JsonNode.Parse(value.GetRawText());
        var merged = node.Deserialize<AppSettings>(Json) ?? throw new InvalidDataException(L.T("Ayarlar okunamadı."));
        Validate(merged);
        if (selection.Widgets)
        {
            var existing = current.Widgets.Concat(current.Removed).GroupBy(widget => widget.Id).ToDictionary(group => group.Key, group => group.First());
            foreach (var widget in merged.Widgets.Concat(merged.Removed))
            {
                if (existing.TryGetValue(widget.Id, out var sameId) && sameId.Type != widget.Type)
                    throw new InvalidDataException(L.T("Yedekteki widget kimliği mevcut bir başka widget türüyle çakışıyor."));
                // Dosya kişisel içerik içeriyor olsa bile kullanıcı seçmedikçe içe alınmaz.
                if (!selection.Personal)
                {
                    var safe = widget.Settings.Where(pair => SafeWidgetKeys.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value);
                    widget.Settings = existing.TryGetValue(widget.Id, out var old) && old.Type == widget.Type
                        ? new Dictionary<string, string>(old.Settings) : new();
                    foreach (var pair in safe) widget.Settings[pair.Key] = pair.Value;
                }
            }
            // Yeni yerleşimde olmayan widget'ın içeriği de silinmez; yeniden eklenebilir.
            var ids = merged.Widgets.Concat(merged.Removed).Select(widget => widget.Id).ToHashSet();
            foreach (var old in existing.Values.Where(widget => !ids.Contains(widget.Id)))
                merged.Removed.Add(JsonSerializer.Deserialize<WidgetConfig>(JsonSerializer.Serialize(old, Json), Json)!);
        }
        return merged;
    }

    private static void Validate(AppSettings settings)
    {
        CommandLibrary.ValidateSettings(settings);
        WorkspaceService.ValidateProfiles(settings);
        if (settings.Language is not ("tr" or "en")) throw new InvalidDataException(L.T("Desteklenmeyen arayüz dili."));
        static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool valid)
        { if (!valid) throw new InvalidDataException(L.T("Yedekte geçersiz ayar değerleri var.")); }
        Require(settings.Scale is >= .6 and <= 1.6 && settings.CardRadius is >= 0 and <= 64 && settings.DockIconSize is >= 16 and <= 128);
        Require(settings.DockMagnification is >= 0 and <= .8 && settings.DockShowDelayMs is >= 0 and <= 1500 &&
            settings.DockHideDelayMs is >= 0 and <= 3000 && settings.DockBottomGap is >= 0 and <= 48);
        static bool Color(string? text) => text is not null && Regex.IsMatch(text, "^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$");
        Require(Color(settings.Accent) && Color(settings.CardColor) && (settings.BarColor is "" or "accent" || Color(settings.BarColor)));
        Require((settings.ThemeStyle is "glass" or "minimal" or "dynamic" || ThemeService.Presets.ContainsKey(settings.ThemeStyle ?? "")) && settings.ThemeTone is "" or "dark" or "light" or "clear");
        Require(settings.FontName is { Length: <= 200 } && settings.DockMonitor is { Length: <= 300 } && settings.TopBarMonitor is { Length: <= 300 });
        Require(settings.Widgets is not null && settings.Removed is not null && settings.Profiles is not null && settings.ProfileLooks is not null &&
            settings.Hotkeys is not null && settings.HiddenBarItems is not null && settings.StartLook is not null && settings.CalendarUrls is not null && settings.Shelf is not null && settings.Reminders is not null);
        foreach (var widget in settings.Widgets!.Concat(settings.Removed!))
        {
            Require(widget is not null && !string.IsNullOrWhiteSpace(widget.Id) && KnownWidget(widget.Type) &&
                double.IsFinite(widget.Left) && double.IsFinite(widget.Top) && widget.Opacity is >= .2 and <= 1 && widget.Settings is not null);
            Require(widget!.Settings.All(pair => pair.Value is not null));
        }
        Require(settings.Widgets.Select(widget => widget.Id).Distinct().Count() == settings.Widgets.Count);
        Require(settings.Widgets.Concat(settings.Removed).Select(widget => widget.Id).Distinct().Count() == settings.Widgets.Count + settings.Removed.Count);
        void CheckPins(IEnumerable<DockItem>? pins, int depth)
        {
            if (pins is null) return;
            Require(depth < 8 && pins.Count() <= 500);
            foreach (var pin in pins) { Require(pin is not null && !string.IsNullOrWhiteSpace(pin.Id) && pin.Name is not null); CheckPins(pin!.Children, depth + 1); }
        }
        CheckPins(settings.DockItems, 0); CheckPins(settings.StartPins, 0);
        Require(settings.StartLook!.Folders is not null && settings.StartLook.Folders.All(item => item is not null));
        var chords = new HashSet<string>(StringComparer.Ordinal);
        Require(settings.Hotkeys!.All(pair => Shortcuts.All.Any(shortcut => shortcut.Id == pair.Key) && pair.Value is not null));
        foreach (var shortcut in Shortcuts.All)
        {
            string chord = settings.Hotkeys.GetValueOrDefault(shortcut.Id, shortcut.Default);
            if (chord.Length == 0) continue;
            Require(Shortcuts.TryParse(chord, out var modifiers, out var key) && Shortcuts.Validate(modifiers, key) is null && chords.Add(Shortcuts.Format(modifiers, key)));
        }
        Require(settings.CalendarUrl is not null && settings.CalendarUrls!.All(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https"));
        Require(settings.CalendarUrl == "" || Uri.TryCreate(settings.CalendarUrl, UriKind.Absolute, out var calendar) && calendar.Scheme == "https");
        Require(settings.Shelf!.All(path => path is not null) && settings.Reminders!.All(reminder => reminder is not null && reminder.Text is not null));
        Require(settings.HiddenActivities != null && settings.BarPinned != null && settings.BarOrder != null && settings.BarCustomHidden != null && settings.BarUsageMode is >= 0 and <= 3);
        Require(settings.HiddenBarItems!.All(item => item is not null));
        Require(settings.PeripheralPin != null && settings.PeripheralNames?.Values.All(name => name is { Length: <= 60 }) == true &&
            settings.HiddenPeripherals?.All(key => key is not null) == true && settings.PeripheralLow?.Values.All(level => level is >= 0 and <= 100) == true);
        foreach (var profile in settings.Profiles!)
        {
            Require(profile.Value is not null);
            foreach (var item in profile.Value!) Require(item is not null && item.Id is not null && KnownWidget(item.Type) && double.IsFinite(item.Left) && double.IsFinite(item.Top) && item.Opacity is >= .2 and <= 1);
        }
        foreach (var look in settings.ProfileLooks!.Values)
            Require(look is not null && Color(look.Accent) && Color(look.CardColor) && (look.BarColor is "" or "accent" || Color(look.BarColor)) && look.FontName is not null && look.CardRadius is >= 0 and <= 64);
    }

    internal static void Write(string path, SettingsBackupDocument document, bool overwrite = false)
    {
        CheckDocument(document);
        var text = JsonSerializer.Serialize(document, Json);
        if (System.Text.Encoding.UTF8.GetByteCount(text) > MaxBytes)
            throw new InvalidDataException(L.T("Yedek dosyası çok büyük (en fazla 8 MB). Kişisel içerikleri hariç tutmayı deneyebilirsin."));
        AtomicWrite(path, text, overwrite);
    }

    internal static void AtomicWrite(string path, string text, bool overwrite = true)
    {
        string full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            using (var writer = new StreamWriter(stream)) { writer.Write(text); writer.Flush(); stream.Flush(true); }
            File.Move(temp, full, overwrite);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static IReadOnlyList<string> List(string folder) => Directory.Exists(DirectoryPath(folder))
        ? Directory.GetFiles(DirectoryPath(folder), "*.dwbackup.json").OrderByDescending(Path.GetFileName).ToArray() : Array.Empty<string>();

    internal static void EnsureAutomatic(AppSettings settings, string folder, DateTimeOffset? now = null)
    {
        if (!settings.AutoSettingsBackup) return;
        var time = now ?? DateTimeOffset.Now;
        string path = Path.Combine(DirectoryPath(folder), $"auto-{time:yyyy-MM-dd}.dwbackup.json");
        if (File.Exists(path)) return;
        Write(path, Create(settings, new()));
        var autos = List(folder).Where(file => Path.GetFileName(file).StartsWith("auto-", StringComparison.Ordinal)).ToArray();
        foreach (var old in autos.Skip(10)) File.Delete(old);
    }

    internal static void StageRestore(AppSettings current, SettingsBackupDocument document, BackupSelection requested, string folder)
    {
        var selection = Available(requested, document.Selection);
        var merged = Merge(current, document, selection);
        // Yeniden başlatmaya yalnızca seçilen alanlar taşınır; güncel diğer ayarlar açılışta korunur.
        Write(PendingPath(folder), Create(merged, selection), overwrite: true);
    }

    internal static AppSettings ApplyPending(AppSettings current, string folder)
    {
        string pending = PendingPath(folder);
        if (!File.Exists(pending)) return current;
        var document = Read(pending);
        var merged = Merge(current, document, document.Selection);
        string checkpoint = Path.Combine(DirectoryPath(folder), $"restore-{DateTimeOffset.UtcNow:yyyy-MM-dd-HHmmss}-{Guid.NewGuid():N}.dwbackup.json");
        Write(checkpoint, Create(current, document.Selection));
        AtomicWrite(Path.Combine(folder, "settings.json"), JsonSerializer.Serialize(merged, Json));
        try { File.Delete(pending); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Logger.Error("Uygulanan geri yükleme işareti temizlenemedi: " + ex.GetType().Name, null); }
        return merged;
    }
}

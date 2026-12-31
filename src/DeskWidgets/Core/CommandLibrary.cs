using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DeskWidgets.Core;

public sealed record CommandReference(string Kind, string Value, string Title);
public sealed record CommandLink(string Name, string Target);
public sealed class PersonalCommand
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public List<CommandLink> Targets { get; set; } = new();
}
internal sealed record CommandLaunchResult(int Opened, IReadOnlyList<string> Failed);

/// <summary>Yalnızca seçilmiş hedefleri saklar; arama/pano/not metinleri ve kabuk komut satırları tutulmaz.</summary>
internal sealed class CommandLibrary
{
    internal const int RecentLimit = 12, FavoriteLimit = 12, PersonalLimit = 50, TargetLimit = 12;
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    { "hatırlat", "h", "not", "n", "yap", "y", "bul", "dosya", "d", "çevir", "ara", "g", "indir" };
    private static readonly HashSet<string> BuiltIns = new(StringComparer.Ordinal)
    { "settings", "shortcuts", "start", "wallpaper", "island", "shelf", "screens", "screens-folder", "workspaces" };
    private readonly AppSettings _settings;
    private readonly Action _save;
    private readonly Action<CommandLink> _launch;
    public event Action? Changed;
    internal AppSettings Settings => _settings;

    internal CommandLibrary(AppSettings settings, Action save, Action<CommandLink>? launch = null)
    { _settings = settings; _save = save; _launch = launch ?? Launch; }

    internal static string Normalize(string text) => string.Join(" ", text.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLower(Tr);
    internal static string Identity(CommandReference reference) => reference.Kind + ":" + reference.Value.ToUpperInvariant();
    internal static bool ValidTarget(string? target) => target is { Length: > 0 and <= 4096 } &&
        !target.StartsWith(@"\\", StringComparison.Ordinal) && !target.Any(char.IsControl) &&
        (Path.IsPathFullyQualified(target) && target.IndexOfAny(Path.GetInvalidPathChars()) < 0 ||
         Regex.IsMatch(target, @"^[\p{L}\p{N}_.!{}-]+$"));
    internal static bool ValidReference(CommandReference? reference) => reference is not null && reference.Title is { Length: > 0 and <= 200 } &&
        (reference.Kind switch { "target" => ValidTarget(reference.Value), "builtin" => BuiltIns.Contains(reference.Value),
            "personal" or "workspace" => Guid.TryParseExact(reference.Value, "N", out _), _ => false });

    internal bool IsFavorite(CommandReference reference) => _settings.CommandFavorites.Any(item => Identity(item) == Identity(reference));
    internal void ToggleFavorite(CommandReference reference)
    {
        if (!ValidReference(reference)) throw new InvalidDataException(L.T("Bu sonuç favorilere eklenemez."));
        if (IsFavorite(reference)) _settings.CommandFavorites.RemoveAll(item => Identity(item) == Identity(reference));
        else
        {
            if (_settings.CommandFavorites.Count >= FavoriteLimit) throw new InvalidDataException(L.T("En fazla 12 favori saklayabilirsin."));
            _settings.CommandFavorites.Add(reference);
        }
        Commit();
    }
    internal void Remember(CommandReference? reference)
    {
        if (!_settings.CommandKeepRecents || !ValidReference(reference)) return;
        _settings.CommandRecents.RemoveAll(item => Identity(item) == Identity(reference!));
        _settings.CommandRecents.Insert(0, reference!);
        if (_settings.CommandRecents.Count > RecentLimit) _settings.CommandRecents.RemoveRange(RecentLimit, _settings.CommandRecents.Count - RecentLimit);
        Commit();
    }
    internal void ClearRecents() { _settings.CommandRecents.Clear(); Commit(); }
    internal void SetKeepRecents(bool keep) { _settings.CommandKeepRecents = keep; Commit(); }
    internal void RemoveFavorite(CommandReference reference)
    { _settings.CommandFavorites.RemoveAll(item => Identity(item) == Identity(reference)); Commit(); }

    internal PersonalCommand SavePersonal(string? id, string name, IEnumerable<CommandLink> targets)
    {
        name = string.Join(" ", name.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var draft = new PersonalCommand { Id = id ?? Guid.NewGuid().ToString("N"), Name = name, Targets = targets.ToList() };
        ValidatePersonal(draft);
        if (_settings.PersonalCommands.Any(item => item.Id != draft.Id && Normalize(item.Name) == Normalize(name)))
            throw new InvalidDataException(L.T("Bu takma ad zaten kullanılıyor."));
        var old = _settings.PersonalCommands.FindIndex(item => item.Id == draft.Id);
        if (old >= 0) _settings.PersonalCommands[old] = draft;
        else
        {
            if (_settings.PersonalCommands.Count >= PersonalLimit) throw new InvalidDataException(L.T("En fazla 50 kişisel komut saklayabilirsin."));
            _settings.PersonalCommands.Add(draft);
        }
        // Ad değişince listeler de güncel adı kullanır.
        for (int i = 0; i < _settings.CommandFavorites.Count; i++)
            if (_settings.CommandFavorites[i] is { Kind: "personal" } favorite && favorite.Value == draft.Id)
                _settings.CommandFavorites[i] = favorite with { Title = draft.Name };
        for (int i = 0; i < _settings.CommandRecents.Count; i++)
            if (_settings.CommandRecents[i] is { Kind: "personal" } recent && recent.Value == draft.Id)
                _settings.CommandRecents[i] = recent with { Title = draft.Name };
        Commit(); return draft;
    }
    internal void RemovePersonal(string id)
    {
        _settings.PersonalCommands.RemoveAll(item => item.Id == id);
        _settings.CommandFavorites.RemoveAll(item => item.Kind == "personal" && item.Value == id);
        _settings.CommandRecents.RemoveAll(item => item.Kind == "personal" && item.Value == id);
        Commit();
    }
    internal CommandLaunchResult RunTargets(IEnumerable<CommandLink> targets)
    {
        int opened = 0; var failed = new List<string>();
        foreach (var target in targets.Take(TargetLimit))
        {
            try
            {
                if (!ValidTarget(target.Target)) throw new InvalidDataException();
                if (Path.IsPathFullyQualified(target.Target) && !File.Exists(target.Target) && !Directory.Exists(target.Target)) throw new FileNotFoundException();
                _launch(target); opened++;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException)
            { failed.Add(target.Name); }
        }
        return new(opened, failed);
    }
    internal static void ValidatePersonal(PersonalCommand? item)
    {
        if (item is null || !Guid.TryParseExact(item.Id, "N", out _) || item.Name is not { Length: > 0 and <= 40 } ||
            item.Name.Any(char.IsControl) || Normalize(item.Name).Length == 0 || Reserved.Contains(Normalize(item.Name).Split(' ')[0]) ||
            item.Targets is not { Count: > 0 and <= TargetLimit } ||
            item.Targets.Any(target => target is null || target.Name is not { Length: > 0 and <= 200 } || !ValidTarget(target.Target)) ||
            item.Targets.Select(target => target.Target).Distinct(StringComparer.OrdinalIgnoreCase).Count() != item.Targets.Count)
            throw new InvalidDataException(L.T("Komuta farklı bir ad ve 1–12 farklı uygulama/klasör ekle. Yerleşik komut adlarını kullanma."));
    }
    internal static void ValidateSettings(AppSettings settings)
    {
        if (settings.PersonalCommands is null || settings.CommandFavorites is null || settings.CommandRecents is null ||
            settings.PersonalCommands.Count > PersonalLimit || settings.CommandFavorites.Count > FavoriteLimit || settings.CommandRecents.Count > RecentLimit)
            throw new InvalidDataException(L.T("Komut kayıtları geçersiz."));
        foreach (var item in settings.PersonalCommands) ValidatePersonal(item);
        if (settings.PersonalCommands.Select(item => Normalize(item.Name)).Distinct().Count() != settings.PersonalCommands.Count ||
            settings.PersonalCommands.Select(item => item.Id).Distinct().Count() != settings.PersonalCommands.Count ||
            settings.CommandFavorites.Concat(settings.CommandRecents).Any(item => !ValidReference(item)))
            throw new InvalidDataException(L.T("Komut kayıtlarında geçersiz veya yinelenen alan var."));
    }
    private void Commit() { _save(); Changed?.Invoke(); }
    private static void Launch(CommandLink target)
    {
        var info = Path.IsPathFullyQualified(target.Target)
            ? new ProcessStartInfo(target.Target) { UseShellExecute = true }
            : new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { "shell:AppsFolder\\" + target.Target } };
        Process.Start(info)?.Dispose();
    }
}

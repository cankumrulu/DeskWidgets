namespace DeskWidgets.Core;

public sealed partial class CommandEngine
{
    internal CommandLibrary Library { get; }
    private readonly Action<string> _notify;
    private PersonalCommandsWindow? _libraryWindow;

    internal void OpenLibrary(CommandLink? seed = null)
    {
        if (_libraryWindow is null)
        {
            _libraryWindow = new PersonalCommandsWindow(this, seed);
            _libraryWindow.Closed += (_, _) => _libraryWindow = null;
            _libraryWindow.Show();
        }
        if (_libraryWindow.WindowState == System.Windows.WindowState.Minimized) _libraryWindow.WindowState = System.Windows.WindowState.Normal;
        _libraryWindow.Activate();
    }

    public IReadOnlyList<Command> Query(string input, IReadOnlyList<InstalledApp> apps, int limit = 8)
    {
        limit = Math.Clamp(limit, 1, 40);
        var text = CommandLibrary.Normalize(input);
        if (text.Length == 0)
        {
            var home = new List<Command>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            void Add(CommandReference reference, string source)
            {
                if (!CommandLibrary.ValidReference(reference) || !seen.Add(CommandLibrary.Identity(reference))) return;
                var command = Resolve(reference);
                if (command is not null) home.Add(Prepare(command with { Detail = L.T(source) + " · " + command.Detail }));
            }
            foreach (var favorite in Library.Settings.CommandFavorites) Add(favorite, "Favori");
            foreach (var recent in Library.Settings.CommandRecents) Add(recent, "Son kullanılan");
            foreach (var personal in Library.Settings.PersonalCommands) Add(new("personal", personal.Id, personal.Name), "Komutlarım");
            foreach (var workspace in _manager.Workspaces.Profiles) Add(new("workspace", workspace.Id, workspace.Name), L.T("Çalışma alanı"));
            home.AddRange(Examples().Select(command => command with { IsExample = true }));
            return home.Take(limit).ToArray();
        }
        var personalResults = Library.Settings.PersonalCommands
            .Where(command => Contains(command.Name, input.Trim()) || command.Targets.Any(target => Contains(target.Name, input.Trim())))
            .OrderByDescending(command => CommandLibrary.Normalize(command.Name) == text)
            .ThenBy(command => command.Name.Length)
            .Select(command => Resolve(new("personal", command.Id, command.Name)))
            .OfType<Command>();
        var saved = Library.Settings.CommandFavorites.Concat(Library.Settings.CommandRecents)
            .Where(reference => Contains(reference.Title, input.Trim())).Select(Resolve).OfType<Command>();
        var workspaceSearch = input.Trim();
        foreach (var prefix in new[] { "alan ", "workspace " })
            if (workspaceSearch.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { workspaceSearch = workspaceSearch[prefix.Length..].Trim(); break; }
        var workspaces = _manager.Workspaces.Profiles.Where(profile => Contains(profile.Name, workspaceSearch))
            .Select(profile => Resolve(new("workspace", profile.Id, profile.Name))).OfType<Command>();
        return personalResults.Concat(saved).Concat(workspaces).Concat(QueryCore(input, apps, limit))
            .Select(Prepare).DistinctBy(command => command.Reference is { } reference
                ? CommandLibrary.Identity(reference) : "result:" + command.Title).Take(limit).ToArray();
    }

    private Command? Resolve(CommandReference reference)
    {
        if (!CommandLibrary.ValidReference(reference)) return null;
        if (reference.Kind == "workspace")
        {
            var profile = _manager.Workspaces.Profiles.FirstOrDefault(item => item.Id == reference.Value);
            return profile is null ? null : new Command("\uE737", profile.Name, L.F($"Çalışma alanı · {profile.Windows.Count} pencere"),
                () => _ = RestoreWorkspace(profile.Id)) { Reference = reference with { Title = profile.Name } };
        }
        if (reference.Kind == "target") return new Command("\uE8B7", reference.Title, L.T("Uygulama / dosya / klasör"), () => { }) { Target = reference.Value, Reference = reference };
        if (reference.Kind == "personal")
        {
            var personal = Library.Settings.PersonalCommands.FirstOrDefault(item => item.Id == reference.Value);
            return personal is null ? null : new Command(personal.Targets.Count == 1 ? "\uE71D" : "\uE8F1", personal.Name,
                personal.Targets.Count == 1 ? L.T("Takma ad · ") + personal.Targets[0].Name : L.F($"Birlikte aç · {personal.Targets.Count} hedef · ") + string.Join(", ", personal.Targets.Select(target => target.Name)), () => { })
                { Reference = reference with { Title = personal.Name } };
        }
        var builtIns = new List<Command>(); AddBuiltIns(builtIns, "");
        return builtIns.FirstOrDefault(command => command.Reference?.Value == reference.Value);
    }

    private Command Prepare(Command command)
    {
        var reference = command.Reference ?? (command.Target is { } target ? new CommandReference("target", target, command.Title.Length > 200 ? command.Title[..200] : command.Title) : null);
        if (!CommandLibrary.ValidReference(reference)) return command;
        return command with
        {
            Reference = reference,
            Run = () =>
            {
                var rememberedReference = reference!;
                bool remember = true;
                if (reference!.Kind == "target") remember = Launch(new[] { new CommandLink(reference.Title, reference.Value) });
                else if (reference.Kind == "personal")
                {
                    var current = Library.Settings.PersonalCommands.FirstOrDefault(item => item.Id == reference.Value);
                    if (current is null) { _notify("Bu kişisel komut artık bulunamıyor."); return; }
                    rememberedReference = reference with { Title = current.Name };
                    remember = Launch(current.Targets);
                }
                else command.Run();
                if (remember) Library.Remember(rememberedReference);
            }
        };
    }
    private async Task RestoreWorkspace(string id)
    {
        try { _notify((await _manager.Workspaces.RestoreAsync(id, openMissing: true)).Summary); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { _notify(ex.Message); }
    }
    private bool Launch(IEnumerable<CommandLink> targets)
    {
        var result = Library.RunTargets(targets);
        if (result.Failed.Count > 0) _notify($"{result.Opened} hedef açıldı. Açılamayanlar: " + string.Join(", ", result.Failed));
        return result.Opened > 0;
    }
}

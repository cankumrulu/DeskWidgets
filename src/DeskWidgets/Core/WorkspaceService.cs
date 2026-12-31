using System.Diagnostics;
using System.Drawing;

namespace DeskWidgets.Core;

/// <summary>On-demand capture/restore. No polling while idle; one bounded cancellable restoration at a time.</summary>
internal sealed class WorkspaceService
{
    internal const int ProfileLimit = 20, WindowLimit = 32;
    private readonly AppSettings _settings;
    private readonly Action _save;
    private readonly IWorkspaceDesktop _desktop;
    private readonly TimeSpan _timeout, _settle;
    private CancellationTokenSource? _cancel;
    private TaskCompletionSource? _finished;
    public event Action? Changed;
    public bool Busy => _cancel is not null;
    public string Status { get; private set; } = "";
    public IReadOnlyList<WorkspaceProfile> Profiles => (_settings.Workspaces ??= new()).Where(IsValid).ToArray();

    internal WorkspaceService(AppSettings settings, Action save, IWorkspaceDesktop? desktop = null,
        TimeSpan? timeout = null, TimeSpan? settle = null)
    {
        _settings = settings; _save = save; _desktop = desktop ?? new WorkspaceDesktop();
        _timeout = timeout ?? TimeSpan.FromSeconds(12); _settle = settle ?? TimeSpan.FromMilliseconds(500);
    }

    public IReadOnlyList<WorkspaceCandidate> Capture() => _desktop.ReadWindows().Take(256).ToArray();

    public WorkspaceProfile Save(string name, IEnumerable<WorkspaceCandidate> selection, string? replaceId = null)
    {
        if (Busy) throw new InvalidDataException(L.T("Önce süren çalışma alanı işlemini bitir veya iptal et."));
        var picked = selection.Take(WindowLimit + 1).ToArray();
        if (picked.Length > WindowLimit) throw new InvalidDataException(L.T("Çalışma alanı geçersiz. Bir ad ve en fazla 32 açık pencere seç."));
        var current = _desktop.ReadWindows().Where(window => picked.Any(selected => selected.Handle == window.Handle &&
            selected.ProcessId == window.ProcessId && Same(selected.Target, window.Target))).ToArray();
        var displays = _desktop.ReadDisplays();
        var profile = new WorkspaceProfile { Name = name.Trim(), Id = replaceId ?? Guid.NewGuid().ToString("N") };
        foreach (var window in current)
        {
            var display = displays.FirstOrDefault(d => d.Name.Equals(window.Monitor, StringComparison.OrdinalIgnoreCase));
            if (display is null || display.WorkArea.Width <= 0 || display.WorkArea.Height <= 0) continue;
            var work = display.WorkArea;
            profile.Windows.Add(new WorkspaceWindowPlacement { Target = window.Target, AppName = window.AppName,
                WindowClass = window.WindowClass, Slot = window.Slot, Monitor = display.Name, Maximized = window.Maximized,
                X = (double)(window.NormalBounds.X - work.X) / work.Width, Y = (double)(window.NormalBounds.Y - work.Y) / work.Height,
                Width = (double)window.NormalBounds.Width / work.Width, Height = (double)window.NormalBounds.Height / work.Height });
        }
        Validate(profile);
        if (Profiles.Any(item => item.Id != profile.Id && item.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(L.T("Bu adla bir çalışma alanı zaten var."));
        int index = _settings.Workspaces.FindIndex(item => item.Id == profile.Id);
        if (index < 0 && _settings.Workspaces.Count >= ProfileLimit) throw new InvalidDataException(L.T("En fazla 20 çalışma alanı saklayabilirsin."));
        if (index < 0) _settings.Workspaces.Add(profile); else _settings.Workspaces[index] = profile;
        Commit(); return profile;
    }

    public void Rename(string id, string name)
    {
        var profile = Profiles.Single(item => item.Id == id);
        string next = name.Trim();
        if (next.Length is < 1 or > 40 || next.Any(char.IsControl) || Profiles.Any(item => item.Id != id && item.Name.Equals(next, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(L.T("Çalışma alanına 1–40 karakterlik benzersiz bir ad ver."));
        profile.Name = next;
        for (int i = 0; i < _settings.CommandFavorites.Count; i++)
            if (_settings.CommandFavorites[i] is { Kind: "workspace" } item && item.Value == id) _settings.CommandFavorites[i] = item with { Title = next };
        for (int i = 0; i < _settings.CommandRecents.Count; i++)
            if (_settings.CommandRecents[i] is { Kind: "workspace" } item && item.Value == id) _settings.CommandRecents[i] = item with { Title = next };
        Commit();
    }

    public void Remove(string id)
    {
        _settings.Workspaces.RemoveAll(item => item.Id == id);
        _settings.CommandFavorites.RemoveAll(item => item.Kind == "workspace" && item.Value == id);
        _settings.CommandRecents.RemoveAll(item => item.Kind == "workspace" && item.Value == id);
        Commit();
    }

    public void Cancel() => _cancel?.Cancel();
    public async Task CancelAndWaitAsync() { Cancel(); if (_finished is { } finished) await finished.Task; }

    public async Task<WorkspaceRestoreResult> RestoreAsync(string id, bool openMissing, CancellationToken cancellation = default)
    {
        if (Busy) throw new InvalidDataException(L.T("Önce süren çalışma alanı işlemini bitir veya iptal et."));
        var profile = Profiles.FirstOrDefault(item => item.Id == id) ?? throw new InvalidDataException(L.T("Çalışma alanı bulunamadı."));
        Validate(profile);
        // A rename/delete elsewhere cannot alter an in-flight operation.
        var pending = profile.Windows.ToList();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _cancel = stop; _finished = finished;
        int placed = 0, failed = 0, launched = 0, fallback = 0;
        bool cancelled = false;
        var used = new HashSet<IntPtr>();
        var attempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seen = new Dictionary<IntPtr, TimeSpan>();
        var watch = Stopwatch.StartNew();
        try
        {
            stop.Token.ThrowIfCancellationRequested();
            var existing = _desktop.ReadWindows();
            var oldHandles = existing.Select(window => window.Handle).ToHashSet();
            SetStatus(L.T("Çalışma alanı hazırlanıyor…"));
            if (openMissing)
                foreach (var target in pending.Select(window => window.Target).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    stop.Token.ThrowIfCancellationRequested();
                    if (existing.Any(window => Same(window.Target, target))) continue;
                    attempted.Add(target);
                    try { _desktop.Launch(target); launched++; }
                    catch (Exception ex) when (Expected(ex)) { attempted.Remove(target); failed++; }
                }
            do
            {
                stop.Token.ThrowIfCancellationRequested();
                var windows = _desktop.ReadWindows();
                var displays = _desktop.ReadDisplays();
                foreach (var saved in pending.ToArray())
                {
                    stop.Token.ThrowIfCancellationRequested();
                    var matches = windows.Where(window => !used.Contains(window.Handle) && Same(window.Target, saved.Target))
                        .OrderByDescending(window => Same(window.WindowClass, saved.WindowClass)).ThenBy(window => Math.Abs(window.Slot - saved.Slot)).ToArray();
                    var window = matches.FirstOrDefault();
                    if (window is null) continue;
                    if (!oldHandles.Contains(window.Handle))
                    {
                        if (!seen.TryGetValue(window.Handle, out var first)) { first = watch.Elapsed; seen[window.Handle] = first; }
                        if (watch.Elapsed - first < _settle) continue;
                    }
                    var display = displays.FirstOrDefault(d => Same(d.Name, saved.Monitor));
                    bool movedToPrimary = display is null;
                    display ??= displays.FirstOrDefault(d => d.Primary) ?? displays.FirstOrDefault();
                    bool ok = false;
                    try { ok = display is not null && _desktop.Place(window, display, Bounds(saved, display.WorkArea), saved.Maximized); }
                    catch (Exception ex) when (Expected(ex)) { }
                    used.Add(window.Handle); pending.Remove(saved);
                    if (ok) { placed++; if (movedToPrimary) fallback++; } else failed++;
                    SetStatus(L.F($"{placed + failed}/{profile.Windows.Count} pencere işlendi…"));
                }
                if (pending.Count == 0 || !openMissing || !pending.Any(window => attempted.Contains(window.Target)) || watch.Elapsed >= _timeout) break;
                await Task.Delay(100, stop.Token);
            } while (watch.Elapsed < _timeout);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { cancelled = true; }
        catch (Exception ex) when (Expected(ex)) { failed += pending.Count; pending.Clear(); }
        finally
        {
            _cancel = null; _finished = null;
            finished.TrySetResult();
        }
        var result = new WorkspaceRestoreResult(placed, pending.Count, failed, launched, fallback, cancelled);
        SetStatus(result.Summary); return result;
    }

    internal static Rectangle Bounds(WorkspaceWindowPlacement saved, Rectangle work)
    {
        int width = Math.Clamp((int)Math.Round(saved.Width * work.Width), Math.Min(96, work.Width), work.Width);
        int height = Math.Clamp((int)Math.Round(saved.Height * work.Height), Math.Min(64, work.Height), work.Height);
        int x = Math.Clamp(work.X + (int)Math.Round(saved.X * work.Width), work.Left, work.Right - width);
        int y = Math.Clamp(work.Y + (int)Math.Round(saved.Y * work.Height), work.Top, work.Bottom - height);
        return new(x, y, width, height);
    }

    internal static bool ValidTarget(string? target) => target is not null && CommandLibrary.ValidTarget(target) &&
        (Path.IsPathFullyQualified(target) ? string.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase) :
            target.Count(c => c == '!') == 1 && target.Split('!').All(part => part.Length > 0));
    internal static void Validate(WorkspaceProfile profile)
    {
        if (profile is null || !Guid.TryParseExact(profile.Id, "N", out _) || profile.Name is not { Length: > 0 and <= 40 } ||
            string.IsNullOrWhiteSpace(profile.Name) || profile.Name.Any(char.IsControl) || profile.Windows is not { Count: > 0 and <= WindowLimit } ||
            profile.Windows.Any(w => w is null || !ValidTarget(w.Target) || w.AppName is not { Length: > 0 and <= 200 } || w.AppName.Any(char.IsControl) ||
                w.WindowClass is not { Length: <= 256 } || w.WindowClass.Any(char.IsControl) || w.Slot is < 0 or > 255 ||
                w.Monitor is not { Length: > 0 and <= 300 } || w.Monitor.Any(char.IsControl) ||
                !double.IsFinite(w.X) || !double.IsFinite(w.Y) || w.X is < -4 or > 4 || w.Y is < -4 or > 4 ||
                !double.IsFinite(w.Width) || !double.IsFinite(w.Height) || w.Width is <= 0 or > 4 || w.Height is <= 0 or > 4))
            throw new InvalidDataException(L.T("Çalışma alanı geçersiz. Bir ad ve en fazla 32 açık pencere seç."));
        if (profile.Windows.Select(w => (w.Target.ToUpperInvariant(), w.WindowClass, w.Slot)).Distinct().Count() != profile.Windows.Count)
            throw new InvalidDataException(L.T("Çalışma alanı kayıtları geçersiz."));
    }
    internal static void ValidateProfiles(AppSettings settings)
    {
        if (settings.Workspaces is null || settings.Workspaces.Count > ProfileLimit) throw new InvalidDataException(L.T("Çalışma alanı kayıtları geçersiz."));
        foreach (var profile in settings.Workspaces) Validate(profile);
        if (settings.Workspaces.Select(p => p.Id).Distinct().Count() != settings.Workspaces.Count ||
            settings.Workspaces.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != settings.Workspaces.Count)
            throw new InvalidDataException(L.T("Çalışma alanı kayıtları geçersiz."));
    }
    private static bool IsValid(WorkspaceProfile profile) { try { Validate(profile); return true; } catch (InvalidDataException) { return false; } }
    private static bool Same(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);
    private static bool Expected(Exception ex) => ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException;
    private void SetStatus(string text) { Status = text; Changed?.Invoke(); }
    private void Commit() { _save(); Changed?.Invoke(); }
}

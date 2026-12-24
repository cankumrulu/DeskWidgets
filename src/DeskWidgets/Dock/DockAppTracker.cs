using System.Diagnostics;
using DeskWidgets.Core;

namespace DeskWidgets.Docking;

internal sealed record DockProcess(string ExePath, string? AppId);

/// <summary>Dock'un tanıdığı uygulamaları son pencere kapandıktan sonra da süreç kimliğiyle izler.</summary>
internal sealed class DockAppTracker
{
    private readonly Dictionary<string, RunningApp> _known = new(StringComparer.OrdinalIgnoreCase);

    public List<RunningApp> Read(IEnumerable<DockItem> pinned, Func<string, string> resolvePath)
    {
        var windows = RunningApps.Read();
        var shortcuts = pinned.ToArray();
        var candidates = _known.Values.Concat(windows)
            .Concat(shortcuts.Select(item => new RunningApp(item.Id,
                Path.IsPathFullyQualified(item.Id) ? item.Id : resolvePath(item.Id), item.Label, Array.Empty<IntPtr>())))
            .ToArray();
        var names = candidates.Where(app => CanTrack(app.ExePath))
            .Select(app => Path.GetFileNameWithoutExtension(app.ExePath)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var packageIds = shortcuts.Select(item => item.Id).Where(id => id.Contains('!')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var processes = new List<DockProcess>();
        using var current = Process.GetCurrentProcess();
        int session = current.SessionId;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id == Environment.ProcessId || process.SessionId != session) continue;
                    bool named = names.Contains(process.ProcessName);
                    if (!named && packageIds.Count == 0) continue;
                    var appId = RunningApps.PackagedAppId(process.Id);
                    if (!named && (appId is null || !packageIds.Contains(appId))) continue;
                    var path = RunningApps.ExePath(process.Id);
                    if (CanTrack(path)) processes.Add(new DockProcess(path, appId));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
                {
                    // Süreç, pencere listesinin okunmasından sonra kapanmış olabilir.
                }
            }
        }
        return Merge(windows, candidates, processes);
    }

    internal List<RunningApp> Merge(IReadOnlyList<RunningApp> windows, IEnumerable<RunningApp> candidates,
        IReadOnlyList<DockProcess> processes)
    {
        var result = windows.ToList();
        var visiblePaths = windows.Select(app => app.ExePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var visibleKeys = windows.Select(app => app.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var app in candidates.Concat(_known.Values))
        {
            if (!CanTrack(app.ExePath) && !app.Key.Contains('!')) continue;
            if (visibleKeys.Contains(app.Key) || (app.ExePath.Length > 0 && visiblePaths.Contains(app.ExePath))) continue;
            var match = processes.FirstOrDefault(process =>
                (CanTrack(app.ExePath) && app.ExePath.Equals(process.ExePath, StringComparison.OrdinalIgnoreCase)) ||
                app.Key.Equals(process.AppId, StringComparison.OrdinalIgnoreCase));
            if (match is null) continue;
            result.Add(app with { ExePath = match.ExePath, Windows = Array.Empty<IntPtr>() });
            visibleKeys.Add(app.Key);
            visiblePaths.Add(match.ExePath);
        }
        _known.Clear();
        foreach (var app in result)
            _known[app.Key] = app with { Windows = Array.Empty<IntPtr>() };
        return result;
    }

    internal static bool CanTrack(string path) => Path.IsPathFullyQualified(path) &&
        Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
        Path.GetFileName(path).ToLowerInvariant() is not ("explorer.exe" or "applicationframehost.exe" or "rundll32.exe" or "dllhost.exe");
}

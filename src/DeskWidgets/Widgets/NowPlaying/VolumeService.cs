using System.Diagnostics;
using DeskWidgets.Core;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace DeskWidgets.Widgets.NowPlaying;

/// <summary>Level 0–1 arası. IsApp: çalan uygulamanın sesi mi, yoksa sistem sesi mi.</summary>
public sealed record VolumeState(float Level, bool Muted, bool IsApp);

/// <summary>
/// Çalan uygulamanın ses düzeyini yönetir (Windows ses karıştırıcısındaki sürgü).
/// Uygulamanın ses oturumu bulunamazsa sistem sesine düşer.
/// </summary>
public static class VolumeService
{
    /// <summary>Karıştırıcıdaki bir uygulama; aynı adlı süreçlerin oturumları birlikte yönetilir. Path sistem sesinde null.</summary>
    public sealed record App(string Key, string Name, string? Path, float Level, bool Muted);

    private const string SystemKey = "";

    public static IReadOnlyList<App> Apps()
    {
        var apps = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
        ForSessions(session =>
        {
            if (session.State == AudioSessionState.AudioSessionStateExpired) return;
            if (Identify(session) is not { } id || apps.ContainsKey(id.Key)) return;
            var volume = session.SimpleAudioVolume;
            apps[id.Key] = new App(id.Key, id.Name, id.Path, volume.Volume, volume.Mute);
        });
        // Sistem sesleri en altta.
        return apps.Values.OrderBy(a => a.Key == SystemKey).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static void SetApp(string key, double? level = null, bool? muted = null) => ForSessions(session =>
    {
        if (Identify(session) is not { } id || !id.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) return;
        var volume = session.SimpleAudioVolume;
        if (level is { } value) volume.Volume = (float)Math.Clamp(value, 0, 1);
        if (muted is { } mute) volume.Mute = mute;
    });

    private static (string Key, string Name, string? Path)? Identify(AudioSessionControl session)
    {
        if (session.IsSystemSoundsSession) return (SystemKey, L.T("Sistem sesleri"), null);
        try
        {
            using var process = Process.GetProcessById((int)session.GetProcessID);
            var name = process.ProcessName;
            string? path = null, title = null;
            try
            {
                path = process.MainModule?.FileName;
                if (path is not null) title = FileVersionInfo.GetVersionInfo(path).FileDescription;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { } // Yükseltilmiş süreç.
            return (name, string.IsNullOrWhiteSpace(title) ? name : title, path);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return null; } // Süreç kapanmış.
    }

    private static void ForSessions(Action<AudioSessionControl> action)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            var sessions = device.AudioSessionManager.Sessions;
            for (int i = 0; i < sessions.Count; i++) action(sessions[i]);
        }
        catch (Exception ex)
        {
            Logger.Error("Ses oturumlarına erişilemedi", ex);
        }
    }

    public static VolumeState? Get(string sourceId)
    {
        VolumeState? state = null;
        Use(sourceId, (sessions, master) => state = sessions.Count > 0
            ? new VolumeState(sessions[0].Volume, sessions[0].Mute, true)
            : new VolumeState(master.MasterVolumeLevelScalar, master.Mute, false));
        return state;
    }

    public static void SetLevel(string sourceId, double level)
    {
        var value = (float)Math.Clamp(level, 0, 1);
        Use(sourceId, (sessions, master) =>
        {
            if (sessions.Count == 0)
            {
                master.MasterVolumeLevelScalar = value;
                master.Mute = false;
            }
            foreach (var session in sessions)
            {
                session.Volume = value;
                session.Mute = false;
            }
        });
    }

    public static void ToggleMute(string sourceId) => Use(sourceId, (sessions, master) =>
    {
        if (sessions.Count == 0) master.Mute = !master.Mute;
        else
        {
            bool mute = !sessions[0].Mute;
            foreach (var session in sessions) session.Mute = mute;
        }
    });

    private static void Use(string sourceId, Action<List<SimpleAudioVolume>, AudioEndpointVolume> action)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);

            var matches = new List<SimpleAudioVolume>();
            var sessions = device.AudioSessionManager.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                var session = sessions[i];
                if (Matches(sourceId, session.GetProcessID)) matches.Add(session.SimpleAudioVolume);
            }

            action(matches, device.AudioEndpointVolume);
        }
        catch (Exception ex)
        {
            Logger.Error("Ses düzeyine erişilemedi", ex);
        }
    }

    /// <summary>"Spotify.exe", "SpotifyAB.SpotifyMusic_...!Spotify", "chrome" gibi kimlikleri süreç adıyla eşler.</summary>
    private static bool Matches(string sourceId, uint processId)
    {
        if (processId == 0) return false;
        try
        {
            using var process = Process.GetProcessById((int)processId);
            var name = process.ProcessName;
            return name.Length > 2 && sourceId.Contains(name, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false; // Süreç bu arada kapanmış.
        }
    }
}

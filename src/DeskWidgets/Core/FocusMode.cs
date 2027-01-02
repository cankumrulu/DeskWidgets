using System.Windows.Threading;

namespace DeskWidgets.Core;

/// <summary>
/// Tek düğmeyle odaklanma: 25 dakikalık Pomodoro, sade üst çubuk, gizlenen Dock, DeskWidgets sesleri ve küçük bildirimler kapalı,
/// hareketli duvar kâğıdı duraklamış.
/// Windows'un kendi bildirimlerine dokunmaz. Hatırlatıcılar yine çalar.
/// </summary>
internal static class FocusMode
{
    internal const int Minutes = 25;

    internal static event Action? Changed;

    /// <summary>Odakta üst çubukta kalan öğeler.</summary>
    internal static bool Keeps(string barItem) => barItem is "clock" or "battery" or "volume";

    internal static void Toggle()
    {
        if (Active) Stop();
        else Start();
    }
    private static DispatcherTimer? _end;

    /// <summary>Duvar kâğıdı iş parçacığı da okur.</summary>
    internal static bool Active => _active;
    private static volatile bool _active;

    internal static void Start()
    {
        Stop();
        var length = TimeSpan.FromMinutes(Minutes);
        LiveTimers.Set(nameof(FocusMode), L.T("Odaklanma"), length, length);
        _end = new DispatcherTimer { Interval = length };
        _end.Tick += (_, _) =>
        {
            Stop();
            ToastWindow.Show(L.T("Odak süresi bitti"), L.T("5 dakikalık bir mola ver."), sticky: true);
        };
        _end.Start();
        _active = true;
        Changed?.Invoke();
    }

    internal static void Stop()
    {
        bool was = _active;
        _active = false;
        _end?.Stop();
        _end = null;
        LiveTimers.Remove(nameof(FocusMode));
        if (was) Changed?.Invoke();
    }

    /// <summary>Odakta üst çubukta gösterilmeyen küçük bildirimler.</summary>
    internal static bool Silences(string islandKey) => _active && islandKey is "copy" or "notice";
}

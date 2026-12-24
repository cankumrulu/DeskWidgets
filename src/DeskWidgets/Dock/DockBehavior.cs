using DeskWidgets.Core;

namespace DeskWidgets.Docking;

/// <summary>Platformdan bağımsız sınırlar; eski ayarlarda mevcut görünüm korunur.</summary>
internal static class DockBehavior
{
    public static double Magnification(AppSettings settings) => double.IsFinite(settings.DockMagnification)
        ? Math.Clamp(settings.DockMagnification, 0, .8) : .45;
    public static int BottomGap(AppSettings settings) => Math.Clamp(settings.DockBottomGap, 0, 48);
    public static int ShowDelay(AppSettings settings) => Math.Clamp(settings.DockShowDelayMs, 0, 1500);
    public static int HideDelay(AppSettings settings) => Math.Clamp(settings.DockHideDelayMs, 0, 3000);
    public static bool ShowUnpinned(RunningApp app, bool showBackground) => showBackground || app.Windows.Count > 0;
}

/// <summary>120 ms'lik mevcut Dock döngüsünü kullanır; ek zamanlayıcı oluşturmaz.</summary>
internal sealed class DockVisibilityDelay
{
    private bool? _target;
    private TimeSpan _since;

    public void Reset() => _target = null;

    public bool Update(bool hidden, bool target, TimeSpan now, int showDelayMs, int hideDelayMs)
    {
        if (hidden == target) { Reset(); return hidden; }
        if (_target != target) { _target = target; _since = now; }
        int delay = target ? hideDelayMs : showDelayMs;
        if (now - _since < TimeSpan.FromMilliseconds(delay)) return hidden;
        Reset();
        return target;
    }
}

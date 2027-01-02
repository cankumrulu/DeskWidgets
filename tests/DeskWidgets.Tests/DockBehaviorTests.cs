using System.Text.Json;
using DeskWidgets.Core;
using DeskWidgets.Docking;

internal static class DockBehaviorTests
{
    public static void Run(Action<string, bool, string> verify)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{}")!;
        verify("Dock davranışı: eski ayarlarla görünüm ve zamanlama korunur", settings.DockMagnification == .45 && settings.DockBottomGap == 6 && settings.DockShowDelayMs == 0 && settings.DockHideDelayMs == 0 && settings.DockShowBackgroundApps, "");
        var recent = new List<DockItem>();
        foreach (var id in new[]{"a","b","c","d","C"}) DockWindow.Remember(recent,new DockItem(id,id));
        verify("Dock: son üç uygulama isteğe bağlı ve tekrarsız", !settings.DockShowRecent && string.Join("",recent.Select(i=>i.Id))=="Cdb", "");
        settings.DockMagnification = double.NaN;
        verify("Dock davranışı: bozuk büyüme güvenli varsayılana döner", DockBehavior.Magnification(settings) == .45, "");
        settings.DockMagnification = 20; settings.DockBottomGap = -100; settings.DockShowDelayMs = -10; settings.DockHideDelayMs = int.MaxValue;
        verify("Dock davranışı: yerel değerler güvenli sınırda tutulur", DockBehavior.Magnification(settings) == .8 && DockBehavior.BottomGap(settings) == 0 && DockBehavior.ShowDelay(settings) == 0 && DockBehavior.HideDelay(settings) == 3000, "");
        var delay = new DockVisibilityDelay();
        bool Update(bool hidden, bool target, int ms, int show = 300, int hide = 600) => delay.Update(hidden, target, TimeSpan.FromMilliseconds(ms), show, hide);
        verify("Dock gecikmesi: gizlenme beklemesi sırasında görünür kalır", !Update(false, true, 0) && !Update(false, true, 599), "");
        verify("Dock gecikmesi: süre dolunca gizlenir", Update(false, true, 600), "");
        verify("Dock gecikmesi: görünme beklemesi sırasında gizli kalır", Update(true, false, 700) && Update(true, false, 999), "");
        verify("Dock gecikmesi: süre dolunca görünür", !Update(true, false, 1000), "");
        delay.Reset();
        Update(false, true, 0); Update(false, false, 500);
        verify("Dock gecikmesi: fare geri gelince bekleme iptal edilir", !Update(false, true, 600) && !Update(false, true, 1199) && Update(false, true, 1200), "");
        delay.Reset();
        Update(true, false, 0); Update(true, true, 250);
        verify("Dock gecikmesi: alt kenardan ayrılınca görünme iptal edilir", Update(true, false, 300) && Update(true, false, 599) && !Update(true, false, 600), "");
        delay.Reset();
        verify("Dock gecikmesi: sıfır değer anında geçiş yapar", Update(false, true, 0, 0, 0) && !Update(true, false, 1, 0, 0), "");
        delay.Reset(); Update(false, true, 0); delay.Reset();
        verify("Dock gecikmesi: tur/menü/sürükleme eski beklemeyi temizler", !Update(false, true, 900) && Update(false, true, 1500), "");
        var app = new RunningApp("test", @"C:\Apps\Test.exe", "Test", Array.Empty<IntPtr>());
        verify("Dock arka plan: gizleme yalnızca penceresiz uygulamayı süzer", !DockBehavior.ShowUnpinned(app, false) && DockBehavior.ShowUnpinned(app, true) && DockBehavior.ShowUnpinned(app with { Windows = new[] { new IntPtr(123) } }, false), "");
        var tracker = new DockAppTracker();
        tracker.Merge(new[] { app with { Windows = new[] { new IntPtr(123) } } }, Array.Empty<RunningApp>(), new[] { new DockProcess(app.ExePath, null) });
        var background = tracker.Merge(Array.Empty<RunningApp>(), Array.Empty<RunningApp>(), new[] { new DockProcess(app.ExePath, null) });
        _ = background.Where(item => DockBehavior.ShowUnpinned(item, false)).ToList();
        var again = tracker.Merge(Array.Empty<RunningApp>(), Array.Empty<RunningApp>(), new[] { new DockProcess(app.ExePath, null) });
        verify("Dock arka plan: gizleme uygulama takibini silmez", again.Count == 1 && DockBehavior.ShowUnpinned(again[0], true), "");
        settings = new AppSettings { DockMagnification = .7, DockBottomGap = 24, DockShowDelayMs = 300, DockHideDelayMs = 1000, DockShowBackgroundApps = false };
        var doc = SettingsBackup.Create(settings, new());
        var restored = SettingsBackup.Merge(new(), doc, new());
        verify("Dock davranışı: tüm tercihler yedeklenip geri gelir", restored.DockMagnification == .7 && restored.DockBottomGap == 24 && restored.DockShowDelayMs == 300 && restored.DockHideDelayMs == 1000 && !restored.DockShowBackgroundApps, "");
        foreach (var key in new[] { "DockMagnification", "DockBottomGap", "DockShowDelayMs", "DockHideDelayMs", "DockShowBackgroundApps" }) doc.Values.Remove(key);
        restored = SettingsBackup.Merge(settings, doc, new());
        verify("Dock davranışı: eski yedekler yeni tercihleri sıfırlamaz", restored.DockBottomGap == 24 && restored.DockShowDelayMs == 300 && !restored.DockShowBackgroundApps, "");
        foreach (var (key, value) in new[] { ("DockMagnification", 2d), ("DockBottomGap", -1d), ("DockShowDelayMs", -1d), ("DockHideDelayMs", 4000d) })
        {
            var bad = SettingsBackup.Create(settings, new()); bad.Values[key] = JsonSerializer.SerializeToElement(value);
            bool rejected = false;
            try { SettingsBackup.Merge(new(), bad, new()); } catch (System.IO.InvalidDataException) { rejected = true; }
            verify("Dock yedeği: geçersiz değer reddedilir · " + key, rejected, "");
        }
    }
}

using System.Drawing;
using System.Text.Json;
using DeskWidgets.Core;

internal static class WorkspaceTests
{
    internal sealed class Desktop : IWorkspaceDesktop
    {
        public List<WorkspaceCandidate> Windows = new();
        public List<WorkspaceDisplay> Displays = new() { new("main", new(0, 0, 1920, 1080), new(0, 40, 1920, 1000), true),
            new("left", new(-2560, 0, 2560, 1440), new(-2560, 0, 2560, 1400), false) };
        public List<string> Launched = new();
        public List<(WorkspaceCandidate Window, WorkspaceDisplay Display, Rectangle Bounds, bool Maximized)> Placed = new();
        public Action<string>? OnLaunch;
        public Func<WorkspaceCandidate, bool>? OnPlace;
        public IReadOnlyList<WorkspaceCandidate> ReadWindows() => Windows.ToArray();
        public IReadOnlyList<WorkspaceDisplay> ReadDisplays() => Displays.ToArray();
        public void Launch(string target) { Launched.Add(target); OnLaunch?.Invoke(target); }
        public bool Place(WorkspaceCandidate window, WorkspaceDisplay display, Rectangle bounds, bool maximized)
        { Placed.Add((window, display, bounds, maximized)); return OnPlace?.Invoke(window) ?? true; }
    }
    internal static WorkspaceCandidate Window(int id, string target = @"C:\Apps\Editor.exe", int slot = 0, string monitor = "main", bool maximized = false) =>
        new(new IntPtr(id), 100 + id, target, "Editor", "EditorWindow", slot, "PRIVATE document title", monitor,
            monitor == "left" ? new(-2400, 150, 1200, 900) : new(200, 140, 900, 650), maximized);

    public static void Run(Action<string, bool, string> verify)
    {
        void Check(string name, bool ok) => verify("Çalışma alanı: " + name, ok, "");
        void Reject(string name, Action action) { bool rejected = false; try { action(); } catch (InvalidDataException) { rejected = true; } Check(name, rejected); }
        var settings = new AppSettings { AutoSettingsBackup = false };
        var desktop = new Desktop(); desktop.Windows.AddRange(new[] { Window(1), Window(2, slot: 1, monitor: "left", maximized: true) });
        int saved = 0;
        var service = new WorkspaceService(settings, () => saved++, desktop, TimeSpan.FromMilliseconds(35), TimeSpan.Zero);
        Check("eski ayarlarda boş başlar ve kendiliğinden uygulama açmaz", JsonSerializer.Deserialize<AppSettings>("{}")!.Workspaces.Count == 0 && desktop.Launched.Count == 0);
        var selected = service.Capture();
        desktop.Windows[0] = desktop.Windows[0] with { NormalBounds = new(250, 200, 960, 500) };
        var profile = service.Save("Çalışma Özel", selected);
        Check("seçimden sonra güncel konum tekrar okunur", saved == 1 && profile.Windows[0].X == 250d / 1920 && profile.Windows[0].Height == .5);
        Check("ekran, sıra ve büyütülmüş durum saklanır", profile.Windows[1].Monitor == "left" && profile.Windows[1].Slot == 1 && profile.Windows[1].Maximized);
        var grouped = WorkspaceDesktop.AssignSlots(new[] { Window(4), Window(3), Window(5, @"C:\Apps\Other.exe") });
        Check("aynı EXE kullanan tarayıcı profilleri benzersiz pencere sırası alır", grouped.Where(w => w.Target.EndsWith("Editor.exe")).Select(w => w.Slot).SequenceEqual(new[] { 0, 1 }) && grouped.Last().Slot == 0);
        var json = JsonSerializer.Serialize(profile);
        Check("başlık, süreç kimliği ve pencere tanıtıcısı kaydedilmez", !json.Contains("PRIVATE") && !json.Contains("Caption") && !json.Contains("Handle") && !json.Contains("ProcessId"));
        Check("Windows 10 UWP çerçevesinin başlığı uygulama adına sızmaz", WorkspaceDesktop.PersistentAppName(
            new DeskWidgets.Docking.RunningApp("Microsoft.Editor_123!App", @"C:\Windows\System32\ApplicationFrameHost.exe", "PRIVATE document title", Array.Empty<IntPtr>()), "Microsoft.Editor_123!App") == "Microsoft.Editor");
        Check("ayar JSON turu kaydı korur", JsonSerializer.Deserialize<WorkspaceProfile>(json)!.Windows[1].Monitor == "left");
        Reject("boş seçim reddedilir", () => service.Save("Boş", Array.Empty<WorkspaceCandidate>()));
        var beforeReuse = desktop.Windows[0]; desktop.Windows[0] = beforeReuse with { ProcessId = 999 };
        Reject("yeniden kullanılan pencere tanıtıcısı seçimi değiştirmez", () => service.Save("Reuse", new[] { beforeReuse }));
        desktop.Windows[0] = beforeReuse;
        Reject("yinelenen ad reddedilir", () => service.Save("çalışma özel", selected));
        Reject("URL ve komut satırları uygulama hedefi olamaz", () => WorkspaceService.Validate(new WorkspaceProfile { Name = "Bad", Windows = new() { new() { Target = "cmd /c echo test" } } }));
        Check("yalnızca EXE veya paketli uygulama kimliği kabul edilir", WorkspaceService.ValidTarget(@"C:\Apps\Editor.exe") && WorkspaceService.ValidTarget("Microsoft.Test_123!App") &&
            !WorkspaceService.ValidTarget(@"C:\Scripts\unsafe.ps1") && !WorkspaceService.ValidTarget("https://example.com") && !WorkspaceService.ValidTarget(@"\\server\app.exe"));
        var broken = JsonSerializer.Deserialize<WorkspaceProfile>(json)!; broken.Windows[0].Width = double.NaN;
        Reject("bozuk sayı reddedilir", () => WorkspaceService.Validate(broken));
        broken = JsonSerializer.Deserialize<WorkspaceProfile>(json)!; broken.Windows.Add(broken.Windows[0]);
        Reject("yinelenen pencere sırası reddedilir", () => WorkspaceService.Validate(broken));
        var reference = new CommandReference("workspace", profile.Id, profile.Name);
        settings.CommandFavorites.Add(reference); settings.CommandRecents.Add(reference);
        service.Rename(profile.Id, "Odak");
        Check("yeniden adlandırma favori ve geçmiş kimliğini korur", profile.Id == reference.Value && settings.CommandFavorites[0].Title == "Odak" && settings.CommandRecents[0].Title == "Odak");
        var result = service.RestoreAsync(profile.Id, true).GetAwaiter().GetResult();
        Check("açık pencereler yeniden açılmadan yerleştirilir", result.Placed == 2 && result.Launched == 0 && desktop.Launched.Count == 0);
        Check("aynı uygulamanın iki penceresi farklı tanıtıcılara eşleşir", desktop.Placed.Select(p => p.Window.Handle).Distinct().Count() == 2 && desktop.Placed[1].Maximized);
        desktop.Displays.RemoveAt(1); desktop.Placed.Clear();
        result = service.RestoreAsync(profile.Id, false).GetAwaiter().GetResult();
        Check("eksik ekran ana ekrana görünür biçimde düşer", result.Fallback == 1 && desktop.Placed.All(p => desktop.Displays[0].WorkArea.Contains(p.Bounds)));
        foreach (var scale in new[] { 1d, 1.25, 1.5, 2d })
        {
            var work = new Rectangle(-3200, -400, (int)(1920 * scale), (int)(1000 * scale));
            var box = WorkspaceService.Bounds(profile.Windows[0], work);
            Check($"%{scale * 100:0} ölçek geometrisi negatif koordinatta sığar", work.Contains(box) && Math.Abs(box.Width - 960 * scale) < 2);
        }
        var offsetDisplay = new WorkspaceDisplay("offset", new(-1920, -1080, 1920, 1080), new(-1880, -1020, 1880, 1020), false);
        var rect = new Rectangle(-1800, -950, 800, 500);
        Check("görev çubuğu ve üst çubuk koordinat dönüşümü kaymaz", WorkspaceDesktop.ToScreen(WorkspaceDesktop.ToWorkspace(rect, offsetDisplay), offsetDisplay) == rect &&
            WorkspaceDesktop.ToWorkspace(rect, offsetDisplay, true) == rect);
        desktop.Windows.Clear(); desktop.Placed.Clear();
        result = service.RestoreAsync(profile.Id, false).GetAwaiter().GetResult();
        Check("yalnızca açıkları yerleştir seçeneği uygulama başlatmaz", result.Missing == 2 && desktop.Launched.Count == 0);
        desktop.OnLaunch = target => desktop.Windows.AddRange(new[] { Window(10, target), Window(11, target, slot: 1) });
        result = service.RestoreAsync(profile.Id, true).GetAwaiter().GetResult();
        Check("kapalı uygulama bir kez açılıp pencereleri beklenir", result.Placed == 2 && result.Launched == 1 && desktop.Launched.Count == 1);
        desktop.OnPlace = _ => false;
        result = service.RestoreAsync(profile.Id, false).GetAwaiter().GetResult();
        Check("yetki veya kapanan pencere hatası raporlanır", result.Failed == 2 && result.Placed == 0 && !service.Busy);
        desktop.Windows.Clear(); desktop.OnLaunch = _ => throw new FileNotFoundException();
        result = service.RestoreAsync(profile.Id, true).GetAwaiter().GetResult();
        Check("eksik EXE diğer işleri kilitlemez ve beklemeye girmez", result.Failed == 1 && result.Missing == 2 && !service.Busy);
        var partialSettings = new AppSettings(); var partialDesktop = new Desktop();
        partialDesktop.Windows.AddRange(new[] { Window(20), Window(21, @"C:\Apps\Other.exe") });
        var partialService = new WorkspaceService(partialSettings, () => { }, partialDesktop);
        var partialProfile = partialService.Save("Partial", partialService.Capture());
        partialDesktop.Windows.RemoveAt(1); partialDesktop.OnLaunch = _ => throw new FileNotFoundException();
        var partial = partialService.RestoreAsync(partialProfile.Id, true).GetAwaiter().GetResult();
        Check("bir uygulamanın açılamaması diğer açık pencereyi engellemez", partial.Placed == 1 && partial.Failed == 1 && partial.Missing == 1);
        desktop.OnLaunch = _ => { };
        var pending = service.RestoreAsync(profile.Id, true);
        Reject("ikinci eşzamanlı geri yükleme engellenir", () => service.RestoreAsync(profile.Id, true).GetAwaiter().GetResult());
        service.CancelAndWaitAsync().GetAwaiter().GetResult(); result = pending.GetAwaiter().GetResult();
        Check("iptal tamamlanır ve arka plan beklemesi durur", result.Cancelled && !service.Busy);
        int launches = desktop.Launched.Count;
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel(); result = service.RestoreAsync(profile.Id, true, cancelled.Token).GetAwaiter().GetResult();
            Check("önceden iptal edilen işlem uygulama açmaz", result.Cancelled && desktop.Launched.Count == launches);
        }
        result = service.RestoreAsync(profile.Id, true).GetAwaiter().GetResult();
        Check("pencere açmayan uygulama zaman aşımıyla tamamlanır", !service.Busy && result.Missing == 2 && !result.Cancelled);
        desktop.Windows.AddRange(new[] { Window(1), Window(2, slot: 1) });
        var document = SettingsBackup.Create(settings, new BackupSelection());
        Check("yedek çalışma alanını içerir", SettingsBackup.Merge(new AppSettings(), document, new BackupSelection()).Workspaces[0].Name == "Odak");
        document.Values.Remove("Workspaces");
        Check("eski yedek mevcut çalışma alanlarını sıfırlamaz", SettingsBackup.Merge(settings, document, new BackupSelection()).Workspaces.Count == 1);
        service.Remove(profile.Id);
        Check("silme uygulamalara dokunmadan favori ve geçmişi temizler", settings.Workspaces.Count == 0 && settings.CommandFavorites.Count == 0 && settings.CommandRecents.Count == 0 && desktop.Windows.Count == 2);
    }
}

using DeskWidgets.Docking;
using System.Diagnostics;

internal static class DockAppTests
{
    public static void Run(Action<string, bool, string> verify)
    {
        const string exe = @"C:\Apps\Codex\Codex.exe";
        const string key = "OpenAI.Codex_test!App";
        var windowed = new RunningApp(key, exe, "Codex", new[] { new IntPtr(1234) });
        var processes = new[] { new DockProcess(exe, key) };
        var tracker = new DockAppTracker();
        tracker.Merge(new[] { windowed }, Array.Empty<RunningApp>(), processes);
        var background = tracker.Merge(Array.Empty<RunningApp>(), Array.Empty<RunningApp>(), processes);
        verify("Dock: son pencere kapanınca çalışan uygulama kalır",
            background is [{ Windows.Count: 0, Name: "Codex" }], "");
        var reopened = tracker.Merge(new[] { windowed }, Array.Empty<RunningApp>(), processes);
        verify("Dock: yeniden açılan pencere tek simgede toplanır",
            reopened.Count == 1 && reopened[0].Windows.Count == 1, "");
        var stopped = tracker.Merge(Array.Empty<RunningApp>(), Array.Empty<RunningApp>(), Array.Empty<DockProcess>());
        verify("Dock: süreç bitince çalışma göstergesi kalkar", stopped.Count == 0, "");
        var pinned = windowed with { ExePath = "", Windows = Array.Empty<IntPtr>() };
        var startup = new DockAppTracker().Merge(Array.Empty<RunningApp>(), new[] { pinned }, processes);
        verify("Dock: sabitlenmiş paket uygulaması penceresiz başlangıçta tanınır",
            startup.Count == 1 && startup[0].ExePath == exe && startup[0].Windows.Count == 0, "");
        var otherPath = new[] { new DockProcess(@"C:\Other\Codex.exe", null) };
        var different = new DockAppTracker().Merge(Array.Empty<RunningApp>(), new[] { windowed }, otherPath);
        verify("Dock: aynı exe adı başka klasördeyse karıştırılmaz", different.Count == 0, "");
        var duplicates = new DockAppTracker().Merge(Array.Empty<RunningApp>(), new[] { windowed, windowed },
            new[] { processes[0], processes[0] });
        verify("Dock: çok süreçli uygulama tek arka plan simgesi olur", duplicates.Count == 1, "");
        verify("Dock: ortak Windows süreçleri arka plan uygulaması sayılmaz",
            !DockAppTracker.CanTrack(@"C:\Windows\explorer.exe") &&
            !DockAppTracker.CanTrack(@"C:\Windows\System32\ApplicationFrameHost.exe") &&
            !DockAppTracker.CanTrack(@"C:\Windows\System32\rundll32.exe"), "");
        VerifyExit(verify);
    }

    private static void VerifyExit(Action<string, bool, string> verify)
    {
        var executable = Path.Combine(AppContext.BaseDirectory, "DeskWidgets.Tests.exe");
        using var child = Process.Start(new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            ArgumentList = { "--dock-lifetime-child" }
        })!;
        try
        {
            var ready = child.StandardOutput.ReadLineAsync();
            if (!ready.Wait(TimeSpan.FromSeconds(10)) || ready.Result != "ready")
                throw new InvalidOperationException("Dock test süreci başlatılamadı.");
            var app = new RunningApp(executable, executable, "Dock test süreci", Array.Empty<IntPtr>());
            var matches = DockAppLifetime.Find(app);
            var target = matches.Single(process => process.Id == child.Id);
            verify("Dock çıkış: süreç tam dosya yolu ve oturumla bulunur",
                matches.All(process => process.Id != Environment.ProcessId) && target.ExePath == executable, "");
            var remaining = DockAppLifetime.RequestCloseAsync(app).GetAwaiter().GetResult();
            verify("Dock çıkış: normal kapatmadan sonra arka plan süreci onay için kalır",
                remaining.Any(process => process.Id == child.Id) && !child.HasExited, "");
            verify("Dock çıkış: süreç kimliği değişmişse sonlandırılmaz",
                !DockAppLifetime.Terminate(target with { Started = target.Started.AddSeconds(-1) }) && !child.HasExited, "");
            verify("Dock çıkış: onaylanan test süreci tamamen kapanır",
                DockAppLifetime.Terminate(target) && child.WaitForExit(3000), "");
            verify("Dock çıkış: ortak Windows ana süreçlerinde kapatma sunulmaz",
                !DockAppLifetime.CanExit(app with { ExePath = @"C:\Windows\explorer.exe" }) &&
                !DockAppLifetime.CanExit(app with { ExePath = "" }), "");
        }
        finally
        {
            if (!child.HasExited) { child.Kill(entireProcessTree: true); child.WaitForExit(3000); }
        }
    }
}

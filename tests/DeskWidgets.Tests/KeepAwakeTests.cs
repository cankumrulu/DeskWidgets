using System.Diagnostics;
using DeskWidgets.Core;

internal static class KeepAwakeTests
{
    private sealed class Backend : IKeepAwakeBackend
    {
        public readonly List<string> Calls = new();
        public bool FailPower, FailScreen, FailRelease;
        public void SetPowerRequest(bool enabled)
        {
            Calls.Add(enabled ? "power-on" : "power-off");
            if (FailPower) throw new InvalidOperationException("power failure");
        }
        public IDisposable SuppressScreenSaver()
        {
            Calls.Add("screen-on");
            if (FailScreen) throw new InvalidOperationException("screen failure");
            return new Lease(this);
        }
        private sealed class Lease(Backend owner) : IDisposable
        {
            public void Dispose()
            {
                owner.Calls.Add("screen-off");
                if (owner.FailRelease) throw new InvalidOperationException("restore failure");
            }
        }
    }

    public static void Run(Action<string, bool, string> verify)
    {
        void Check(string name, bool ok) => verify("Uyanık tut: " + name, ok, "");
        var backend = new Backend();
        using (var session = new KeepAwakeSession(backend))
        {
            Check("başlangıçta kapalı ve kaynak yok", !session.Enabled && backend.Calls.Count == 0);
            session.SetEnabled(true); session.SetEnabled(true);
            Check("güç ve ekran koruyucu koruması birlikte açılır; yinelenmez", session.Enabled && backend.Calls.SequenceEqual(new[] { "power-on", "screen-on" }));
            session.SetEnabled(false); session.SetEnabled(false);
            Check("kapanış eski ekran koruyucuyu ve güç durumunu geri verir", !session.Enabled && backend.Calls.SequenceEqual(new[] { "power-on", "screen-on", "screen-off", "power-off" }));
            session.SetEnabled(true);
        }
        Check("dispose etkin korumayı bırakır", backend.Calls.TakeLast(2).SequenceEqual(new[] { "screen-off", "power-off" }));
        backend = new Backend { FailScreen = true };
        using (var session = new KeepAwakeSession(backend))
        {
            try { session.SetEnabled(true); } catch (InvalidOperationException) { }
            Check("ekran koruyucu engellenemezse açık görünmez ve güç isteği geri alınır", !session.Enabled && backend.Calls.Last() == "power-off");
        }
        backend = new Backend { FailPower = true };
        using (var session = new KeepAwakeSession(backend))
        {
            try { session.SetEnabled(true); } catch (InvalidOperationException) { }
            Check("güç hatasında ekran koruyucu değiştirilmez", !session.Enabled && backend.Calls.SequenceEqual(new[] { "power-on" }));
        }
        backend = new Backend();
        using (var session = new KeepAwakeSession(backend))
        {
            session.SetEnabled(true); backend.FailRelease = true;
            try { session.SetEnabled(false); } catch (InvalidOperationException) { }
            Check("geri yükleme hatası tekrar denenebilir", session.Enabled);
            backend.FailRelease = false; session.SetEnabled(false);
            Check("geri yükleme tekrarında normal kapanır", !session.Enabled);
            bool rejected = false;
            Task.Run(() => { try { session.SetEnabled(true); } catch (InvalidOperationException) { rejected = true; } }).GetAwaiter().GetResult();
            Check("isteği başka iş parçacığına taşımaz", rejected);
        }
        Check("hatalı bekçi komutları ayar değiştirmez", ScreenSaverLease.WatchAndRestore(0, "invalid") == 1);
    }

    internal static void Native(string appPath)
    {
        appPath = Path.GetFullPath(appPath);
        bool initial = ScreenSaverLease.ReadScreenSaver();
        try
        {
            ScreenSaverLease.WriteScreenSaver(true);
            using (var session = new KeepAwakeSession(new WindowsKeepAwakeBackend(appPath)))
            {
                session.SetEnabled(true);
                if (!session.Enabled || ScreenSaverLease.ReadScreenSaver()) throw new Exception("Screen saver protection not acquired.");
                session.SetEnabled(false);
                if (!ScreenSaverLease.ReadScreenSaver()) throw new Exception("Screen saver not restored on disable.");
            }
            Console.WriteLine("PASS: native enable/disable prevents screen saver and restores its original active state");
            ScreenSaverLease.WriteScreenSaver(false);
            using (var session = new KeepAwakeSession(new WindowsKeepAwakeBackend(appPath))) { session.SetEnabled(true); }
            if (ScreenSaverLease.ReadScreenSaver()) throw new Exception("Originally disabled screen saver was enabled.");
            Console.WriteLine("PASS: originally disabled screen saver stays disabled after dispose");
            ScreenSaverLease.WriteScreenSaver(true);
            using var owner = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                ArgumentList = { "--awake-owner", appPath },
            })!;
            try
            {
                string? ready = owner.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
                if (ready != "READY" || ScreenSaverLease.ReadScreenSaver()) throw new Exception("Crash-test owner not ready: " + ready);
                owner.Kill(); owner.WaitForExit(5000); // Only our isolated test process, never the real app.
                if (!SpinWait.SpinUntil(ScreenSaverLease.ReadScreenSaver, TimeSpan.FromSeconds(6))) throw new Exception("Watchdog did not restore after parent termination.");
                Console.WriteLine("PASS: helper restores screen saver after parent process termination");
            }
            finally { if (!owner.HasExited) { owner.Kill(); owner.WaitForExit(5000); } }
        }
        finally { ScreenSaverLease.WriteScreenSaver(initial); }
        if (ScreenSaverLease.ReadScreenSaver() != initial) throw new Exception("Initial screen saver setting was not preserved.");
        Console.WriteLine("PASS: user's original screen saver state preserved");
    }

    internal static void Owner(string appPath)
    {
        using var session = new KeepAwakeSession(new WindowsKeepAwakeBackend(appPath));
        session.SetEnabled(true);
        Console.WriteLine("READY"); Console.Out.Flush();
        Thread.Sleep(Timeout.Infinite);
    }
}

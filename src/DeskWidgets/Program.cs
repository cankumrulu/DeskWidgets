using System.Runtime.CompilerServices;
using DeskWidgets.Core;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.SystemMonitor;

namespace DeskWidgets;

internal static class Program
{
    // Watchdogs must survive a UI crash. They don't need WPF resources or a dispatcher.
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is [ScreenSaverLease.WatchArgument, var parentId, var token])
            return int.TryParse(parentId, out int owner) ? ScreenSaverLease.WatchAndRestore(owner, token) : 1;
        if (args is [TaskbarHider.WatchArgument, var id, var state])
        {
            if (!int.TryParse(id, out int pid) || !int.TryParse(state, out int value)) return 1;
            TaskbarHider.WatchAndRestore(pid, value);
            return 0;
        }
        if (args is [GpuSensorHost.Argument]) return GpuSensorHost.Run();
        if (BrowserBridge.IsHostLaunch(args))
        {
            BrowserBridge.RunHost();
            return 0;
        }
        if (args is [PhoneShare.Argument, .. var files])
        {
            PhoneShare.Forward(files);
            return 0;
        }
        if (args is [ToolsSetup.Argument]) return ToolsSetup.Run();
        return RunDesktop();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunDesktop()
    {
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}

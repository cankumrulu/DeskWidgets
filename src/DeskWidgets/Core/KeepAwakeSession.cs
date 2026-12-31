using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeskWidgets.Core;

internal interface IKeepAwakeBackend
{
    void SetPowerRequest(bool enabled);
    IDisposable SuppressScreenSaver();
}

/// <summary>All power calls run on the owning thread; screen saver protection is process-owned.</summary>
internal sealed class KeepAwakeSession : IDisposable
{
    private readonly IKeepAwakeBackend _backend;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private IDisposable? _screenSaver;
    private bool _disposed;
    public bool Enabled { get; private set; }

    public KeepAwakeSession(IKeepAwakeBackend? backend = null) => _backend = backend ?? new WindowsKeepAwakeBackend();

    public void SetEnabled(bool enabled)
    {
        if (Environment.CurrentManagedThreadId != _thread) throw new InvalidOperationException("Keep awake must be changed on its owning thread.");
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (enabled == Enabled) return;
        if (enabled)
        {
            _backend.SetPowerRequest(true);
            try { _screenSaver = _backend.SuppressScreenSaver(); }
            catch { _backend.SetPowerRequest(false); throw; }
            Enabled = true;
        }
        else
        {
            // Keep the state retryable if restoring either native operation fails.
            _screenSaver?.Dispose();
            _screenSaver = null;
            _backend.SetPowerRequest(false);
            Enabled = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        SetEnabled(false);
        _disposed = true;
    }
}

internal sealed class WindowsKeepAwakeBackend(string? executable = null) : IKeepAwakeBackend
{
    public void SetPowerRequest(bool enabled)
    {
        if (SetThreadExecutionState(enabled ? 0x80000003u : 0x80000000u) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows power request failed.");
    }

    public IDisposable SuppressScreenSaver() => ScreenSaverLease.Start(executable ?? Environment.ProcessPath!);

    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint SetThreadExecutionState(uint flags);
}

/// <summary>
/// A short-lived helper owns the temporary screen saver change. It restores on release AND parent crash.
/// No profile/registry writes, timeout/password changes, injected input or background polling.
/// </summary>
internal sealed class ScreenSaverLease : IDisposable
{
    internal const string WatchArgument = "--watch-awake";
    private readonly EventWaitHandle _stop, _done;
    private readonly Process _helper;
    private bool _disposed;

    private ScreenSaverLease(EventWaitHandle stop, EventWaitHandle done, Process helper) => (_stop, _done, _helper) = (stop, done, helper);

    internal static ScreenSaverLease Start(string executable)
    {
        string token = "Local\\DeskWidgets.Awake." + Guid.NewGuid().ToString("N");
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, token + ".ready");
        var stop = new EventWaitHandle(false, EventResetMode.ManualReset, token + ".stop");
        var done = new EventWaitHandle(false, EventResetMode.ManualReset, token + ".done");
        Process? helper = null;
        try
        {
            helper = Process.Start(new ProcessStartInfo(executable)
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                ArgumentList = { WatchArgument, Environment.ProcessId.ToString(), token },
            }) ?? throw new InvalidOperationException("Screen saver guard could not start.");
            if (!ready.WaitOne(TimeSpan.FromSeconds(5))) throw new InvalidOperationException("Screen saver guard could not acquire protection.");
            return new ScreenSaverLease(stop, done, helper);
        }
        catch
        {
            stop.Set(); // Never kill the helper: it must finish restoring even after a startup timeout.
            helper?.Dispose(); stop.Dispose(); done.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _stop.Set();
        if (!_done.WaitOne(TimeSpan.FromSeconds(5))) throw new InvalidOperationException("Screen saver settings could not be restored.");
        if (!_helper.WaitForExit(5000) || _helper.ExitCode != 0) throw new InvalidOperationException("Screen saver guard reported a restore failure.");
        _helper.Dispose(); _stop.Dispose(); _done.Dispose(); _disposed = true;
    }

    internal static int WatchAndRestore(int processId, string token)
    {
        // Tokens are generated locally by Start; reject malformed helper invocations.
        const string prefix = "Local\\DeskWidgets.Awake.";
        if (!token.StartsWith(prefix, StringComparison.Ordinal) || !Guid.TryParseExact(token[prefix.Length..], "N", out _)) return 1;
        try
        {
            using var ready = EventWaitHandle.OpenExisting(token + ".ready");
            using var stop = EventWaitHandle.OpenExisting(token + ".stop");
            using var done = EventWaitHandle.OpenExisting(token + ".done");
            using var exited = new ManualResetEvent(false);
            using var parent = Process.GetProcessById(processId);
            parent.Exited += (_, _) => exited.Set();
            parent.EnableRaisingEvents = true;
            bool changed = false;
            try
            {
                if (parent.HasExited || stop.WaitOne(0)) return 0;
                if (ReadScreenSaver())
                {
                    // Set changed before the native write so even verification failure rolls back.
                    changed = true;
                    WriteScreenSaver(false);
                    if (ReadScreenSaver()) throw new InvalidOperationException("Screen saver change was rejected.");
                }
                ready.Set();
                WaitHandle.WaitAny(new WaitHandle[] { stop, exited });
                return 0;
            }
            finally
            {
                try { if (changed && !ReadScreenSaver()) WriteScreenSaver(true); }
                finally { done.Set(); }
            }
        }
        catch (Exception ex)
        {
            Logger.Error("Uyanık tut ekran koruyucu bekçisi", ex);
            return 1;
        }
    }

    internal static bool ReadScreenSaver()
    {
        if (!GetParameter(0x0010, 0, out int active, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return active != 0;
    }

    internal static void WriteScreenSaver(bool active)
    {
        // Flags=0: change only the current session, never persist or broadcast a profile update.
        if (!SetParameter(0x0011, active ? 1u : 0u, IntPtr.Zero, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetParameter(uint action, uint parameter, out int value, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetParameter(uint action, uint parameter, IntPtr value, uint flags);
}

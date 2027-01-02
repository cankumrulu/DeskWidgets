using System.Diagnostics;
using System.Globalization;

namespace DeskWidgets.Widgets.SystemMonitor;

// Some NVIDIA versions keep nvml.dll mapped after nvmlShutdown and FreeLibrary.
// Scope the driver to one UI-free process shared by the visible system widgets.
internal sealed class GpuSensorHost(string executable) : IDisposable
{
    internal const string Argument = "--sensor-nvidia";
    internal static readonly GpuSensorHost Shared = new(Environment.ProcessPath!);
    private readonly object _gate = new();
    private Process? _child;
    private long _lastRead, _retryAt;
    private bool _disposed;

    internal GpuInfo? Read()
    {
        lock (_gate)
        {
            long now = Environment.TickCount64;
            if (_disposed || now < _retryAt) return null;
            _lastRead = now;
            try
            {
                if (_child?.HasExited == true) Close();
                if (_child == null)
                {
                    if (!File.Exists(Path.Combine(Environment.SystemDirectory, "nvml.dll")))
                    {
                        _retryAt = now + 60000;
                        return null;
                    }
                    _child = Process.Start(new ProcessStartInfo(executable)
                    {
                        ArgumentList = { Argument },
                        UseShellExecute = false, CreateNoWindow = true,
                        RedirectStandardInput = true, RedirectStandardOutput = true
                    }) ?? throw new InvalidOperationException();
                }
                _child.StandardInput.WriteLine("read");
                var line = _child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
                if (line == "none")
                {
                    Close();
                    _retryAt = now + 60000;
                    return null;
                }
                if (line?.Split(' ') is not [var temp, var usage, var used, var total, var power])
                    throw new InvalidDataException("Sensor response");
                var culture = CultureInfo.InvariantCulture;
                return new GpuInfo(uint.Parse(temp, culture), uint.Parse(usage, culture),
                    ulong.Parse(used, culture), ulong.Parse(total, culture),
                    power == "-" ? null : double.Parse(power, culture));
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException
                or System.ComponentModel.Win32Exception or FormatException or OverflowException or InvalidDataException)
            {
                Close();
                _retryAt = now + 30000;
                return null;
            }
        }
    }

    internal void ReleaseIdle()
    {
        lock (_gate)
            if (Environment.TickCount64 - _lastRead >= 15000) Close();
    }

    private void Close()
    {
        using var child = _child;
        _child = null;
        if (child == null) return;
        try { child.StandardInput.Close(); }
        catch (IOException) { }
        child.StandardOutput.Dispose();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Close();
        }
    }

    internal static int Run()
    {
        if (!Console.IsInputRedirected || !Console.IsOutputRedirected) return 1;
        try
        {
            // EOF also handles unexpected termination of the main application.
            while (Console.ReadLine() == "read")
            {
                if (NvidiaGpu.Read() is not { } gpu)
                {
                    Console.WriteLine("none");
                    break;
                }
                var watts = gpu.Watts?.ToString("R", CultureInfo.InvariantCulture) ?? "-";
                Console.WriteLine(FormattableString.Invariant($"{gpu.Temperature} {gpu.Usage} {gpu.MemoryUsed} {gpu.MemoryTotal} {watts}"));
            }
            return 0;
        }
        catch (IOException) { return 0; }
        finally { NvidiaGpu.Shutdown(); }
    }
}

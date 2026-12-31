using System.Runtime.CompilerServices;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Aynı rafı gösteren pencereler ortak aktarımı izler; pencere kapanınca aktarım sürer.</summary>
internal sealed class ShelfTransferSession
{
    private sealed class LatestProgress : IProgress<ShelfTransferProgress>
    {
        private ShelfTransferProgress? _value;
        public ShelfTransferProgress? Value => Volatile.Read(ref _value);
        public void Report(ShelfTransferProgress value) => Volatile.Write(ref _value, value);
    }

    private static readonly ConditionalWeakTable<AppSettings, ShelfTransferSession> Sessions = new();
    private static readonly HashSet<ShelfTransferSession> Active = new();
    private CancellationTokenSource? _cancellation;
    private TaskCompletionSource? _completion;

    public static ShelfTransferSession For(AppSettings settings) => Sessions.GetValue(settings, _ => new ShelfTransferSession());
    public event Action? Changed;
    public bool Busy => _cancellation is not null;
    public bool Cancelling => _cancellation?.IsCancellationRequested == true;
    public ShelfTransferProgress? Progress { get; private set; }
    public string Message { get; private set; } = "";
    public IReadOnlyList<string> Errors { get; private set; } = Array.Empty<string>();

    public async Task<bool> StartAsync(AppSettings settings, Action save, string destination, bool move)
    {
        if (Busy) return false;
        using var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _completion = completion;
        Active.Add(this);
        Progress = new ShelfTransferProgress("", 0, 0, 0, 0, Preparing: true);
        Errors = Array.Empty<string>();
        Message = "";
        var progress = new LatestProgress();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            if (_cancellation != cancellation) return;
            var value = progress.Value;
            if (value is null || ReferenceEquals(Progress, value)) return;
            Progress = value;
            Changed?.Invoke();
        };
        try
        {
            Changed?.Invoke();
            timer.Start();
            var result = await ShelfTransfer.RunAsync(settings.Shelf.ToArray(), destination, move, progress, cancellation.Token);
            Message = (result.Cancelled ? L.T("İptal edildi. ") : "") + L.F($"{result.Completed} öğe tamamlandı.") +
                (result.Failed > 0 ? L.F($" {result.Failed} sorun oluştu.") : "");
            Errors = result.Errors;
            if (result.Cancelled) Message += L.T(" Tamamlanan aktarımlar hedefte kaldı.");
        }
        catch (Exception ex)
        {
            Logger.Error("Raf aktarımı tamamlanamadı", ex);
            Message = L.T("Aktarım tamamlanamadı.");
            Errors = new[] { ex.Message };
        }
        finally
        {
            timer.Stop();
            _cancellation = null;
            Active.Remove(this);
            try
            {
                if (settings.Shelf.RemoveAll(path => !File.Exists(path) && !Directory.Exists(path)) > 0) save();
                Changed?.Invoke();
            }
            finally { completion.TrySetResult(); }
        }
        return true;
    }

    public static async Task CancelAllAsync()
    {
        var sessions = Active.ToArray();
        var pending = sessions.Select(session => session._completion!.Task).ToArray();
        foreach (var session in sessions) session.Cancel();
        await Task.WhenAll(pending);
    }

    public void Cancel()
    {
        _cancellation?.Cancel();
        Changed?.Invoke();
    }
}

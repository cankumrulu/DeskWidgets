using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskWidgets.Core;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace DeskWidgets.Widgets.NowPlaying;

public sealed record MediaSnapshot(
    string Title,
    string Artist,
    string SourceApp,
    bool IsPlaying,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset LastUpdated,
    BitmapImage? Art,
    string SourceId,
    TimeSpan Start,
    bool CanSeek)
{
    /// <summary>SMTC konumu sadece olay anında günceller; çalarken aradaki süreyi biz ekliyoruz.</summary>
    public TimeSpan CurrentPosition
    {
        get
        {
            var position = IsPlaying ? Position + (DateTimeOffset.Now - LastUpdated) : Position;
            if (position < TimeSpan.Zero) return TimeSpan.Zero;
            return Duration > TimeSpan.Zero && position > Duration ? Duration : position;
        }
    }
}

/// <summary>
/// Windows'un medya oturumlarını (SMTC) okur. Spotify, tarayıcıdaki YouTube,
/// Apple Music vb. hangi uygulama Windows'a "çalıyorum" diyorsa onu görür.
/// API anahtarı veya Spotify girişi gerekmez.
/// </summary>
public sealed class MediaService : IDisposable
{
    private readonly object _gate = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private string? _artKey;
    private BitmapImage? _artCache;

    /// <summary>Seçim yeniden yapılırken birden fazla uygulama çalıyorsa Spotify'ı öne al.</summary>
    public bool PreferSpotify { get; set; } = true;

    /// <summary>Şarkı, oynatma durumu veya oturum değişti. Arka plan iş parçacığında tetiklenir.</summary>
    public event Action? Changed;

    public async Task InitAsync()
    {
        _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        _manager.CurrentSessionChanged += OnManagerChanged;
        _manager.SessionsChanged += OnManagerChanged;
        SelectSession();
    }

    private void OnManagerChanged(GlobalSystemMediaTransportControlsSessionManager sender, object args) => SelectSession();

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args) => Changed?.Invoke();

    private List<GlobalSystemMediaTransportControlsSession> _watched = new();

    // Gösterilen uygulama duraklayınca o an çalan başka bir uygulamaya geçilsin.
    private void OnPlaybackChanged(GlobalSystemMediaTransportControlsSession sender, object args) => SelectSession();

    public void SelectSession()
    {
        lock (_gate)
        {
            var manager = _manager;
            if (manager is null) return;

            GlobalSystemMediaTransportControlsSession? next = null;
            try
            {
                Watch(manager.GetSessions());
                next = Pick(_watched, _session, manager.GetCurrentSession(),
                    s => s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                    s => PreferSpotify && s.SourceAppUserModelId.Contains("Spotify", StringComparison.OrdinalIgnoreCase),
                    (a, b) => a.SourceAppUserModelId == b.SourceAppUserModelId);
            }
            catch (Exception ex)
            {
                Logger.Error("Medya oturumu seçilemedi", ex);
            }

            Detach();
            _session = next;
            Attach();
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Gösterilen uygulama çaldığı sürece değişmez; sonradan başlayan ve duraklatılmış olan onun
    /// önüne geçmez. Hiçbiri çalmıyorsa gösterilen (kapandıysa Windows'un güncel oturumu) kalır.
    /// </summary>
    internal static T? Pick<T>(IEnumerable<T> sessions, T? shown, T? current, Func<T, bool> playing, Func<T, bool> preferred,
        Func<T, T, bool> same) where T : class
    {
        var all = sessions.ToList();
        var active = all.Where(playing).ToList();
        bool Is(T session, T? other) => other is not null && same(session, other);
        return active.FirstOrDefault(s => Is(s, shown))
            ?? active.FirstOrDefault(preferred)
            ?? active.FirstOrDefault(s => Is(s, current))
            ?? active.FirstOrDefault()
            ?? all.FirstOrDefault(s => Is(s, shown))
            ?? current;
    }

    // Gösterilmeyen uygulamalar da izlenir: Windows "güncel oturum" haberini oynatma durumu
    // henüz "çalıyor" olmadan verebiliyor, o zaman sonradan başlayan kaçıyordu.
    private void Watch(IEnumerable<GlobalSystemMediaTransportControlsSession> sessions)
    {
        foreach (var session in _watched)
        {
            try { session.PlaybackInfoChanged -= OnPlaybackChanged; }
            catch { /* Oturum çoktan kapanmış olabilir. */ }
        }
        _watched = sessions.ToList();
        foreach (var session in _watched) session.PlaybackInfoChanged += OnPlaybackChanged;
    }

    private void Attach()
    {
        if (_session is null) return;
        _session.MediaPropertiesChanged += OnSessionChanged;
        _session.TimelinePropertiesChanged += OnSessionChanged;
    }

    private void Detach()
    {
        if (_session is null) return;
        try
        {
            _session.MediaPropertiesChanged -= OnSessionChanged;
            _session.TimelinePropertiesChanged -= OnSessionChanged;
        }
        catch
        {
            // Oturum çoktan kapanmış olabilir.
        }
    }

    public async Task<MediaSnapshot?> GetSnapshotAsync()
    {
        var session = _session;
        if (session is null) return null;

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            if (props is null || string.IsNullOrWhiteSpace(props.Title)) return null;

            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();

            // Kapak görseli bazen şarkı değiştikten biraz sonra gelir; gelene kadar önbelleğe alma.
            var key = props.Title + "|" + props.Artist;
            if (key != _artKey)
            {
                _artCache = await LoadArtAsync(props.Thumbnail);
                _artKey = _artCache is null ? null : key;
            }

            return new MediaSnapshot(
                props.Title,
                props.Artist ?? "",
                FriendlyAppName(session.SourceAppUserModelId),
                playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                timeline.Position,
                timeline.EndTime - timeline.StartTime,
                timeline.LastUpdatedTime,
                _artCache,
                session.SourceAppUserModelId,
                timeline.StartTime,
                playback?.Controls.IsPlaybackPositionEnabled == true);
        }
        catch (Exception ex)
        {
            Logger.Error("Medya bilgisi okunamadı", ex);
            return null;
        }
    }

    public Task TogglePlayPauseAsync() => Run(s => s.TryTogglePlayPauseAsync().AsTask());
    public Task NextAsync() => Run(s => s.TrySkipNextAsync().AsTask());
    public Task PreviousAsync() => Run(s => s.TrySkipPreviousAsync().AsTask());

    /// <summary>Şarkı içinde verilen konuma atlar.</summary>
    public Task SeekAsync(TimeSpan position) => Run(s => s.TryChangePlaybackPositionAsync(position.Ticks).AsTask());

    private async Task Run(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> action)
    {
        var session = _session;
        if (session is null) return;
        try { await action(session); }
        catch (Exception ex) { Logger.Error("Medya komutu başarısız", ex); }
    }

    private static async Task<BitmapImage?> LoadArtAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null) return null;
        try
        {
            using var winStream = await thumbnail.OpenReadAsync();
            using var stream = winStream.AsStreamForRead();
            var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            if (memory.Length == 0) return null;
            memory.Position = 0;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 160;
            bitmap.StreamSource = memory;
            bitmap.EndInit();
            bitmap.Freeze(); // Farklı iş parçacıklarından güvenle kullanılabilsin.
            return IsBlank(bitmap) ? null : bitmap;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Video siteleri kapak yerine düz siyah kare verebiliyor; onun yerine nota simgesi gösterilir.</summary>
    internal static bool IsBlank(BitmapSource image)
    {
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
        for (int i = 0; i < pixels.Length; i += 4)
            if (Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2])) > 16) return false;
        return true;
    }

    private static string FriendlyAppName(string appId)
    {
        if (appId.Contains("Spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (appId.Contains("chrome", StringComparison.OrdinalIgnoreCase)) return "Chrome";
        if (appId.Contains("msedge", StringComparison.OrdinalIgnoreCase)) return "Edge";
        if (appId.Contains("firefox", StringComparison.OrdinalIgnoreCase)) return "Firefox";
        if (appId.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase)) return "Apple Music";
        if (appId.Contains("OperaGX", StringComparison.OrdinalIgnoreCase)) return "Opera GX";
        if (appId.Contains("Opera", StringComparison.OrdinalIgnoreCase)) return "Opera";

        var name = appId.Split('!').Last();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Detach();
            Watch([]);
            _session = null;
            if (_manager is not null)
            {
                _manager.CurrentSessionChanged -= OnManagerChanged;
                _manager.SessionsChanged -= OnManagerChanged;
                _manager = null;
            }
        }
    }
}

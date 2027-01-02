using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.NowPlaying;

public partial class NowPlayingWidget : WidgetBase
{
    private const string PlayGlyph = "";
    private const string PauseGlyph = "";
    private const string VolumeGlyph = "";
    private const string MuteGlyph = "";
    private const double VolumeStep = 0.05;
    private const int OffsetStepMs = 500;
    private static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(10);

    private readonly MediaService _media = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private MediaSnapshot? _current;
    private VolumeState? _volume;
    private int _ticks;
    private bool _seeking;
    private bool _refreshing;
    private bool _refreshPending;

    public NowPlayingWidget()
    {
        InitializeComponent();

        _timer.Tick += (_, _) => OnTick();
        _media.Changed += () => Dispatcher.InvokeAsync(RequestRefresh);

        PrevButton.Click += async (_, _) => await _media.PreviousAsync();
        NextButton.Click += async (_, _) => await _media.NextAsync();
        PlayPauseButton.Click += async (_, _) => await _media.TogglePlayPauseAsync();
        BackButton.Click += (_, _) => SeekBy(-SeekStep);
        ForwardButton.Click += (_, _) => SeekBy(SeekStep);
        LyricsButton.Click += (_, _) => SetLyricsVisible(!ShowLyrics);

        MuteButton.Click += (_, _) =>
        {
            if (_current is null) return;
            VolumeService.ToggleMute(_current.SourceId);
            UpdateVolume();
        };
        AttachBar(VolumeArea, fraction => SetVolume(fraction), _ => { });
        AttachBar(SeekArea,
            fraction =>
            {
                if (_current is not { CanSeek: true } s) return;
                _seeking = true;
                Progress.Value = fraction * 100;
                TimeText.Text = Format(s.Duration * fraction);
            },
            fraction =>
            {
                _seeking = false;
                if (_current is { } s) SeekTo(s.Duration * fraction);
            });
        SeekArea.LostMouseCapture += (_, _) => _seeking = false;

        MouseWheel += (_, e) =>
        {
            // Sözlerin üstünde tekerlek metni kaydırır, sesi değiştirmez.
            if (Lyrics.IsMouseOver || _volume is null) return;
            SetVolume(_volume.Level + Math.Sign(e.Delta) * VolumeStep);
            e.Handled = true;
        };
    }

    private bool PreferSpotify => GetBool("preferSpotify", true);
    private bool ShowLyrics => GetBool("showLyrics", false);

    private int OffsetMs =>
        int.TryParse(GetSetting("offsetMs", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms) ? ms : 0;

    public override async void OnStart()
    {
        _media.PreferSpotify = PreferSpotify;
        Lyrics.OffsetMs = OffsetMs;
        ApplyLyricsVisibility();
        try
        {
            await _media.InitAsync();
        }
        catch (Exception ex)
        {
            Logger.Error("Medya oturumlarına erişilemedi", ex);
            EmptyText.Text = L.T("Medya bilgisine erişilemedi");
            return;
        }
        _timer.Start();
        RequestRefresh();
    }

    public override void OnStop()
    {
        _timer.Stop();
        Lyrics.Stop();
        _media.Dispose();
    }

    private void OnTick()
    {
        if (ShowLyrics) Lyrics.UpdateLine();
        if (++_ticks % 5 != 0) return;

        UpdateProgress();
        // Ses dışarıdan (Spotify, karıştırıcı) da değişebiliyor.
        if (_ticks % 10 == 0) UpdateVolume();
    }

    /// <summary>Art arda gelen olayları birleştirir; aynı anda tek okuma yapılır.</summary>
    private async void RequestRefresh()
    {
        if (_refreshing)
        {
            _refreshPending = true;
            return;
        }

        _refreshing = true;
        try
        {
            do
            {
                _refreshPending = false;
                Render(await _media.GetSnapshotAsync());
            } while (_refreshPending);
        }
        catch (Exception ex)
        {
            Logger.Error("Şu an çalan güncellenemedi", ex);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void Render(MediaSnapshot? snapshot)
    {
        _current = snapshot;
        bool hasMedia = snapshot is not null;
        EmptyPanel.Visibility = hasMedia ? Visibility.Collapsed : Visibility.Visible;
        ContentPanel.Visibility = hasMedia ? Visibility.Visible : Visibility.Collapsed;
        // Sözler kapalıyken arama yapılmaz.
        if (ShowLyrics) Lyrics.SetTrack(snapshot);
        if (snapshot is null) return;

        TitleText.Text = snapshot.Title;
        TitleText.ToolTip = snapshot.Title;
        // Sanatçı yoksa satır gizlenir; uygulama adı zaten alt satırda yazıyor.
        ArtistText.Text = snapshot.Artist;
        ArtistText.Visibility = string.IsNullOrWhiteSpace(snapshot.Artist) ? Visibility.Collapsed : Visibility.Visible;
        SourceText.Text = snapshot.SourceApp;
        PlayPauseButton.Content = snapshot.IsPlaying ? PauseGlyph : PlayGlyph;
        BackButton.IsEnabled = ForwardButton.IsEnabled = snapshot.CanSeek;
        BackButton.Opacity = ForwardButton.Opacity = snapshot.CanSeek ? 1 : 0.3;

        TintFrom(snapshot.Art);
        if (snapshot.Art is not null)
        {
            ArtBorder.Background = new ImageBrush(snapshot.Art) { Stretch = Stretch.UniformToFill };
            ArtPlaceholder.Visibility = Visibility.Collapsed;
        }
        else
        {
            ArtBorder.Background = (Brush)FindResource("SubtleFill");
            ArtPlaceholder.Visibility = Visibility.Visible;
        }

        UpdateProgress();
        UpdateVolume();
    }

    private void UpdateProgress()
    {
        if (_seeking) return;

        var s = _current;
        if (s is null || s.Duration <= TimeSpan.Zero)
        {
            SeekArea.Visibility = Visibility.Hidden;
            TimeText.Text = DurationText.Text = "";
            return;
        }

        var position = s.CurrentPosition;
        SeekArea.Visibility = Visibility.Visible;
        Progress.Value = position.TotalSeconds / s.Duration.TotalSeconds * 100;
        Progress.Playing = s.IsPlaying;
        TimeText.Text = Format(position);
        DurationText.Text = Format(s.Duration);
    }

    private void UpdateVolume()
    {
        if (_current is null) return;
        _volume = VolumeService.Get(_current.SourceId);
        if (_volume is null) return;

        var percent = (int)Math.Round(_volume.Level * 100);
        VolumeBar.Value = percent;
        VolumeBar.Opacity = _volume.Muted ? 0.35 : 1;
        VolumeText.Text = $"%{percent}";
        MuteButton.Content = _volume.Muted ? MuteGlyph : VolumeGlyph;
        MuteButton.ToolTip = _volume.IsApp ? L.F($"{_current.SourceApp} sesi") : L.T("Sistem sesi");
        VolumeArea.ToolTip = MuteButton.ToolTip;
    }

    private void SetVolume(double level)
    {
        if (_current is null) return;
        VolumeService.SetLevel(_current.SourceId, level);
        UpdateVolume();
    }

    private void SeekBy(TimeSpan delta)
    {
        if (_current is { } s) SeekTo(s.CurrentPosition + delta);
    }

    private async void SeekTo(TimeSpan position)
    {
        if (_current is not { CanSeek: true } s) return;
        if (position < TimeSpan.Zero) position = TimeSpan.Zero;
        if (position > s.Duration) position = s.Duration;

        // Oynatıcı yeni konumu bildirene kadar çubuk eski yere zıplamasın.
        _current = s with { Position = position, LastUpdated = DateTimeOffset.Now };
        if (ShowLyrics) Lyrics.SetTrack(_current);
        UpdateProgress();
        await _media.SeekAsync(s.Start + position);
    }

    /// <summary>Çubuğa tıklama/sürükleme: hareket ederken preview, bırakınca commit (0–1 arası).</summary>
    private static void AttachBar(FrameworkElement area, Action<double> preview, Action<double> commit)
    {
        double Fraction(MouseEventArgs e) =>
            area.ActualWidth <= 0 ? 0 : Math.Clamp(e.GetPosition(area).X / area.ActualWidth, 0, 1);

        area.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true; // Pencere sürüklenmesin.
            area.CaptureMouse();
            preview(Fraction(e));
        };
        area.MouseMove += (_, e) =>
        {
            if (area.IsMouseCaptured) preview(Fraction(e));
        };
        area.MouseLeftButtonUp += (_, e) =>
        {
            if (!area.IsMouseCaptured) return;
            var fraction = Fraction(e);
            area.ReleaseMouseCapture();
            commit(fraction);
        };
    }

    private System.Windows.Media.Imaging.BitmapImage? _tintedArt;
    private bool _tinted;

    /// <summary>Kapağın baskın rengi ilerleme dalgasına ve kapağın arkasındaki ışığa verilir.</summary>
    private void TintFrom(System.Windows.Media.Imaging.BitmapImage? art)
    {
        if (_tinted && ReferenceEquals(art, _tintedArt)) return;
        (_tintedArt, _tinted) = (art, true);
        Color? color = null;
        if (art is { PixelWidth: > 0, PixelHeight: > 0 })
        {
            var small = new System.Windows.Media.Imaging.TransformedBitmap(art, new ScaleTransform(32d / art.PixelWidth, 32d / art.PixelHeight));
            color = Glass.IconColor(small);
        }
        if (color is not { } tint)
        {
            Progress.Resources.Remove("Accent");
            ArtGlow.Fill = null;
        }
        else
        {
            var brush = new SolidColorBrush(tint);
            brush.Freeze();
            Progress.Resources["Accent"] = brush;
            ArtGlow.Fill = new RadialGradientBrush(Color.FromArgb(0x66, tint.R, tint.G, tint.B), Color.FromArgb(0, tint.R, tint.G, tint.B));
        }
        Progress.InvalidateVisual();
    }

    private void SetLyricsVisible(bool visible)
    {
        SetBool("showLyrics", visible);
        ApplyLyricsVisibility();
        if (visible) Lyrics.SetTrack(_current);
        else Lyrics.Stop();
    }

    private void ApplyLyricsVisibility()
    {
        Lyrics.Visibility = ShowLyrics ? Visibility.Visible : Visibility.Collapsed;
        LyricsButton.Content = ShowLyrics ? L.T("Sözleri gizle ▴") : L.T("Sözleri göster ▾");
    }

    private void ShiftOffset(int deltaMs)
    {
        SetSetting("offsetMs", (OffsetMs + deltaMs).ToString(CultureInfo.InvariantCulture));
        Lyrics.OffsetMs = OffsetMs;
        Lyrics.UpdateLine();
    }

    private static string Format(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    public override IEnumerable<MenuItem> GetMenuItems()
    {
        var prefer = new MenuItem { Header = L.T("Spotify'ı öncelikle göster"), IsCheckable = true, IsChecked = PreferSpotify };
        prefer.Click += (_, _) =>
        {
            SetBool("preferSpotify", prefer.IsChecked);
            _media.PreferSpotify = prefer.IsChecked;
            _media.SelectSession();
        };
        yield return prefer;

        var retry = new MenuItem { Header = L.T("Sözleri yeniden ara") };
        retry.Click += (_, _) => Lyrics.Retry();
        yield return retry;

        var earlier = new MenuItem { Header = L.T("Sözler geç kalıyor (+0,5 sn)") };
        earlier.Click += (_, _) => ShiftOffset(OffsetStepMs);
        yield return earlier;

        var later = new MenuItem { Header = L.T("Sözler erken geliyor (−0,5 sn)") };
        later.Click += (_, _) => ShiftOffset(-OffsetStepMs);
        yield return later;
    }
}

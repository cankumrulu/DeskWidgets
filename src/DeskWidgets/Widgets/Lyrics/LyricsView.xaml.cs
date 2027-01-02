using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using DeskWidgets.Core;
using DeskWidgets.Widgets.NowPlaying;

namespace DeskWidgets.Widgets.Lyrics;

/// <summary>Çalan şarkının sözlerini gösterir; zaman damgalıysa satırı takip eder.</summary>
public partial class LyricsView : UserControl
{
    private const double DimOpacity = 0.4;
    private const double NextOpacity = 0.65;
    private const double IntroFirstOpacity = 0.95;
    private const double IntroOpacity = 0.7;
    private const double IntroAnchor = 0.3; // Girişte ilk satır yukarıda dursun.
    private const double ActiveScale = 1.1;
    private static readonly Duration Transition = TimeSpan.FromMilliseconds(400);
    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    // Satır tam zaman damgasında değişince geç kalmış gibi hissettiriyor; biraz önden git.
    private const int LeadMs = 500;

    private readonly List<TextBlock> _rows = new();

    private MediaSnapshot? _current;
    private MediaSnapshot? _loaded;
    private LyricsResult? _lyrics;
    private CancellationTokenSource? _cts;
    private string? _trackKey;
    private int _shownIndex = int.MinValue;

    // Tekerlekle satır aranırken görünüm şarkıyı takip etmez.
    private bool _browsing;

    public LyricsView()
    {
        InitializeComponent();
        SyncedView.Background = Brushes.Transparent;
        SyncedView.PreviewMouseWheel += (_, e) =>
        {
            _browsing = true;
            double y = ScrollTransform.Y + e.Delta / 3.0, middle = SyncedView.ActualHeight / 2;
            ScrollTransform.BeginAnimation(TranslateTransform.YProperty, null);
            ScrollTransform.Y = Math.Clamp(y, middle - SyncedPanel.ActualHeight, middle);
            e.Handled = true;
        };
        SyncedView.MouseLeave += (_, _) => Follow();
    }

    private void Follow()
    {
        if (!_browsing) return;
        _browsing = false;
        _shownIndex = -2; // Aynı satırda olsa da yeniden ortalansın.
        UpdateLine();
    }

    /// <summary>Tıklanan satır şu an söyleniyor: bu şarkının sözleri ona göre kaydırılır.</summary>
    private void AlignTo(TimeSpan line)
    {
        if (_current is not { } s) return;
        LyricsService.SetSync(s, line - s.CurrentPosition - TimeSpan.FromMilliseconds(OffsetMs));
        _browsing = true;
        Follow();
    }

    /// <summary>Kullanıcının elle yaptığı zamanlama düzeltmesi.</summary>
    public int OffsetMs { get; set; }

    /// <summary>Çalan parça değiştiyse sözleri yeniden arar.</summary>
    public async void SetTrack(MediaSnapshot? snapshot)
    {
        _current = snapshot;
        if (snapshot is null)
        {
            Stop();
            ShowStatus("Şu an bir şey çalmıyor");
            return;
        }

        // Süre birkaç saniye oynuyorsa (Spotify ara değer gönderiyor) aramayı baştan başlatma.
        if (_loaded is { } loaded && _trackKey is not null &&
            loaded.Title == snapshot.Title && loaded.Artist == snapshot.Artist &&
            Math.Abs((loaded.Duration - snapshot.Duration).TotalSeconds) <= 4)
        {
            UpdateLine();
            return;
        }

        // Süre, şarkı adından biraz sonra güncellenebiliyor; anahtara dahil.
        var key = $"{snapshot.Title}|{snapshot.Artist}|{(int)snapshot.Duration.TotalSeconds}";
        if (key == _trackKey)
        {
            UpdateLine();
            return;
        }

        _trackKey = key;
        await LoadAsync(snapshot);
    }

    /// <summary>Süren aramayı iptal eder; bir sonraki SetTrack baştan arar.</summary>
    public void Stop()
    {
        _cts?.Cancel();
        _trackKey = null;
        _lyrics = null;
    }

    public async void Retry()
    {
        if (_current is null) return;
        _trackKey = $"{_current.Title}|{_current.Artist}|{(int)_current.Duration.TotalSeconds}";
        await LoadAsync(_current, refresh: true);
    }

    private async Task LoadAsync(MediaSnapshot track, bool refresh = false)
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        _lyrics = null;
        _loaded = track;
        ShowStatus("Sözler aranıyor…");
        var watch = Stopwatch.StartNew();

        try
        {
            var lyrics = await LyricsService.FindAsync(track.Title, track.Artist, track.Duration, cts.Token, refresh);
            if (cts.IsCancellationRequested) return; // Bu arada başka şarkıya geçildi.
            Show(lyrics);

            // Gecikmeyi gerçek kullanımda teşhis edebilmek için (şarkı adı yazılmaz).
            var at = _current?.CurrentPosition.TotalSeconds ?? 0;
            if (at is > 1.5 and < 20)
                Logger.Error($"Sözler şarkının {at:0.0}. saniyesinde hazır oldu (arama {watch.ElapsedMilliseconds} ms)");
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // Başka şarkıya geçildi ya da sözler kapatıldı.
        }
        catch (Exception ex)
        {
            Logger.Error("Şarkı sözü alınamadı", ex);
            if (!cts.IsCancellationRequested)
                ShowStatus("Bağlantı kurulamadı. Sağ tık → Sözleri yeniden ara.");
        }
    }

    private void Show(LyricsResult? lyrics)
    {
        _lyrics = lyrics;
        if (lyrics is null) ShowStatus("Bu şarkı için söz bulunamadı");
        else if (lyrics.Instrumental) ShowStatus("♪ Enstrümantal ♪");
        else if (lyrics.Synced.Count > 0)
        {
            BuildRows(lyrics.Synced);
            ShowOnly(SyncedView);
            UpdateLine();
        }
        else
        {
            PlainText.Text = lyrics.Plain;
            PlainScroll.ScrollToTop();
            ShowOnly(PlainScroll);
        }
    }

    public void UpdateLine()
    {
        var s = _current;
        var lines = _lyrics?.Synced;
        if (s is null || lines is null || lines.Count == 0) return;

        var position = s.CurrentPosition + TimeSpan.FromMilliseconds(LeadMs + OffsetMs) + LyricsService.Sync(s);

        int index = -1;
        while (index + 1 < lines.Count && lines[index + 1].Time <= position) index++;
        if (index == _shownIndex) return;

        // Yeni şarkının ilk yerleşimi animasyonsuz olsun.
        bool animate = _shownIndex != int.MinValue;
        _shownIndex = index;

        for (int i = 0; i < _rows.Count; i++)
        {
            bool active = i == index;
            var scale = (ScaleTransform)_rows[i].RenderTransform;
            // Sıradaki satır belirgin olsun: giriş müziğinde de sözlerin hazır olduğu görülsün.
            // Giriş müziğinde henüz aktif satır yok; sözler sönük kalmasın.
            double opacity = index < 0 ? (i == 0 ? IntroFirstOpacity : IntroOpacity)
                : active ? 1 : i == index + 1 ? NextOpacity : DimOpacity;
            _rows[i].FontWeight = active ? FontWeights.Bold : FontWeights.SemiBold;
            // Aktif satıra hafif beyaz parıltı.
            _rows[i].Effect = active
                ? new DropShadowEffect { Color = Colors.White, ShadowDepth = 0, BlurRadius = 9, Opacity = 0.55 }
                : null;
            Animate(_rows[i], OpacityProperty, opacity, animate);
            Animate(scale, ScaleTransform.ScaleXProperty, active ? ActiveScale : 1, animate);
            Animate(scale, ScaleTransform.ScaleYProperty, active ? ActiveScale : 1, animate);
        }

        // Aktif satırı ortaya kaydır; girişte ilk satır ortanın üstünde bekler.
        if (_browsing) return;
        SyncedView.UpdateLayout();
        var row = _rows[Math.Max(index, 0)];
        double center = VisualTreeHelper.GetOffset(row).Y + row.ActualHeight / 2;
        Animate(ScrollTransform, TranslateTransform.YProperty, SyncedView.ActualHeight * (index < 0 ? IntroAnchor : 0.5) - center, animate);
    }

    private void BuildRows(IReadOnlyList<LyricLine> lines)
    {
        SyncedPanel.Children.Clear();
        _rows.Clear();
        _browsing = false;
        _shownIndex = int.MinValue;

        foreach (var line in lines)
        {
            var row = new TextBlock
            {
                Text = line.Text.Length > 0 ? line.Text : "♪",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Opacity = DimOpacity,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                // Büyüyen aktif satır kenarlardan taşmasın.
                Margin = new Thickness(16, 6, 16, 6),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(),
            };
            row.Background = Brushes.Transparent;
            row.Cursor = Cursors.Hand;
            row.ToolTip = L.T("Şu an bu satır söyleniyorsa tıkla");
            row.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true; // Pencere sürüklenmesin.
                AlignTo(line.Time);
            };
            _rows.Add(row);
            SyncedPanel.Children.Add(row);
        }
    }

    private static void Animate(IAnimatable target, DependencyProperty property, double to, bool animate)
    {
        // "From" verilmediği için yarıda kalan animasyon bulunduğu yerden devam eder.
        var animation = new DoubleAnimation(to, animate ? Transition : TimeSpan.Zero) { EasingFunction = Ease };
        target.BeginAnimation(property, animation);
    }

    private void ShowStatus(string message)
    {
        StatusText.Text = L.T(message);
        ShowOnly(StatusText);
    }

    private void ShowOnly(UIElement element)
    {
        foreach (var candidate in new UIElement[] { StatusText, SyncedView, PlainScroll })
            candidate.Visibility = candidate == element ? Visibility.Visible : Visibility.Collapsed;
    }
}

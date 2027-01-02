using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DeskWidgets.Widgets.Lyrics;

namespace DeskWidgets.Core;

/// <summary>Açılan müzik kartındaki tek satırlık canlı şarkı sözü.</summary>
public sealed partial class TopBarWindow
{
    /// <summary>Kart açık olduğu sürece sözü arar ve sırayla gösterir; kapanınca arama da zamanlayıcı da durur.</summary>
    private void AttachLyricLine(TextBlock line, Popup popup, Action tick)
    {
        LyricsResult? lyrics = null;
        string title = "", artist = "";
        var duration = TimeSpan.Zero;
        CancellationTokenSource? search = null;
        var lead = TimeSpan.FromMilliseconds(LyricLeadMs());

        void Show(string text)
        {
            if (line.Text == text) return;
            line.Text = text;
            if (SystemParameters.ClientAreaAnimation)
                line.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(.15, 1, TimeSpan.FromMilliseconds(220)));
        }

        async void Find(string name, string by, TimeSpan length)
        {
            search?.Cancel();
            var own = search = new CancellationTokenSource();
            lyrics = null;
            Show(L.T("Sözler aranıyor…"));
            try
            {
                var found = await LyricsService.FindAsync(name, by, length, own.Token);
                if (own.IsCancellationRequested) return;
                lyrics = found;
                if (found is null) Show(L.T("Bu şarkı için söz bulunamadı"));
                else Update();
            }
            catch (OperationCanceledException) when (own.IsCancellationRequested) { }
            catch (Exception ex)
            {
                Logger.Error("Şarkı sözü alınamadı", ex);
                if (!own.IsCancellationRequested) Show(L.T("Sözler alınamadı; bağlantıyı kontrol et."));
            }
        }

        void Update()
        {
            if (_snapshot is not { } track) return;
            // Süre, şarkı adından biraz sonra güncellenebiliyor.
            if (track.Title != title || track.Artist != artist || Math.Abs((track.Duration - duration).TotalSeconds) > 4)
            {
                (title, artist, duration) = (track.Title, track.Artist, track.Duration);
                Find(title, artist, duration);
                return;
            }
            if (lyrics is null) return;
            if (lyrics.Instrumental) Show(L.T("♪ Enstrümantal ♪"));
            else if (lyrics.Synced.Count == 0) Show(L.T("Bu şarkının sözleri zaman damgalı değil"));
            else Show(LyricAt(lyrics.Synced, track.CurrentPosition + lead + LyricsService.Sync(track)));
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => { tick(); Update(); };
        popup.Opened += (_, _) => { Update(); timer.Start(); };
        popup.Closed += (_, _) => { timer.Stop(); search?.Cancel(); };
    }

    /// <summary>Widget'taki gibi biraz önden gider; orada yapılan zamanlama düzeltmesi burada da geçerlidir.</summary>
    private int LyricLeadMs()
    {
        var media = _manager.Settings.Widgets.Concat(_manager.Settings.Removed).FirstOrDefault(w => w.Type == "nowplaying");
        return 500 + (media is not null && media.Settings.TryGetValue("offsetMs", out var value) &&
                      int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var offset) ? offset : 0);
    }

    /// <summary>O anda söylenen satır; giriş müziğinde ve sözsüz aralarda nota işareti.</summary>
    internal static string LyricAt(IReadOnlyList<LyricLine> lines, TimeSpan position)
    {
        int index = -1;
        while (index + 1 < lines.Count && lines[index + 1].Time <= position) index++;
        return index >= 0 && lines[index].Text.Length > 0 ? lines[index].Text : "♪";
    }
}

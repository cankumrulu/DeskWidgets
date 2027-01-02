using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.NowPlaying;

namespace DeskWidgets.Core;

/// <summary>Genişletilmiş müzik kartı ve kapsülün yanındaki bağımsız etkinlik balonu.</summary>
public sealed partial class TopBarWindow
{
    private const double PlayerWidth = 440, BubbleSize = 34, BubbleGap = 10, NarrowestMedia = 140;
    private BitmapSource? _tintedArt;
    private Color _albumTint;
    private bool _albumTintKnown;
    private Grid? _bubble;
    private RingGauge? _bubbleRing;
    private TextBlock? _bubbleIcon;
    private long _bubbleDoneAt;
    private bool _bubbleDownload;
    private bool _bubbleTimer;
    private bool _pinPlayer;

    /// <summary>Albüm kapağının baskın rengi; yalnızca kapak değişince hesaplanır. Gri kapakta vurgu rengi.</summary>
    private Color AlbumTint(BitmapSource? art)
    {
        if (!_albumTintKnown || !ReferenceEquals(art, _tintedArt))
        {
            _tintedArt = art;
            _albumTintKnown = true;
            Color? found = null;
            if (art is { PixelWidth: > 0, PixelHeight: > 0 })
            {
                var small = new TransformedBitmap(art, new ScaleTransform(32d / art.PixelWidth, 32d / art.PixelHeight));
                found = Glass.IconColor(new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0));
            }
            _albumTint = found ?? ThemeService.Brush(ThemeService.AccentHex).Color;
        }
        return _albumTint;
    }

    private static Button RoundButton(string glyph, string tip, double size, bool filled, Action click)
    {
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetValue(Border.CornerRadiusProperty, new CornerRadius(size / 2));
        face.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        face.AppendChild(content);
        var icon = Glyph(glyph);
        icon.FontSize = filled ? 16 : 15;
        var button = new Button
        {
            Width = size, Height = size, Content = icon, ToolTip = tip, Cursor = Cursors.Hand,
            Template = new ControlTemplate(typeof(Button)) { VisualTree = face }, Focusable = true,
            Background = filled ? ThemeService.Brush("#FFF5F7FA") : Brushes.Transparent,
            Foreground = filled ? ThemeService.Brush("#FF101722") : ThemeService.Ink,
        };
        icon.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = button });
        button.MouseEnter += (_, _) => button.Opacity = .82;
        button.MouseLeave += (_, _) => button.Opacity = 1;
        button.Click += (_, _) => click();
        return button;
    }

    private void TogglePlayer()
    {
        if (_player?.IsOpen == true) { ClosePlayer(); return; }
        if (_snapshot == null) return; // Boş kapsül panel açmaz; kartlar arasında gezilir.
        // Kapsüle tıklamak açık kartı zaten kapatmış olur (StaysOpen=false); hemen yeniden açılmasın.
        if (Environment.TickCount64 - _playerClosedAt < 600 && _items["media"].IsMouseOver) return;
        if (_openPopup != null) _openPopup.IsOpen = false;
        double width = Math.Clamp(ActualWidth - 60, 280, PlayerWidth);

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var cover = new Grid { Width = 64, Height = 64, Margin = new Thickness(0, 0, 14, 0) };
        var placeholder = new Border
        {
            CornerRadius = new CornerRadius(14), Background = ThemeService.Tone("#17FFFFFF"), Child = Glyph("\uE8D6"),
        };
        placeholder.Child.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        var art = new Image
        {
            Width = 64, Height = 64, Stretch = Stretch.UniformToFill,
            Clip = new RectangleGeometry(new Rect(0, 0, 64, 64), 14, 14),
        };
        cover.Children.Add(placeholder);
        cover.Children.Add(art);
        head.Children.Add(cover);

        var title = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var artist = new TextBlock { FontSize = 12.5, Opacity = .72, TextTrimming = TextTrimming.CharacterEllipsis };
        var wave = new StackPanel { Orientation = Orientation.Horizontal, Height = 14, Margin = new Thickness(0, 5, 0, 0) };
        foreach (double height in new double[] { 5, 10, 14, 8, 12, 6 })
            wave.Children.Add(new Rectangle { Width = 2.5, Height = height, RadiusX = 1.25, RadiusY = 1.25, Margin = new Thickness(0, 0, 2.5, 0) });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(title);
        text.Children.Add(artist);
        text.Children.Add(wave);
        Grid.SetColumn(text, 1);
        head.Children.Add(text);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        var play = RoundButton("\uE768", L.T("Oynat / duraklat"), 40, true, () => _ = _media.TogglePlayPauseAsync());
        play.Margin = new Thickness(8, 0, 8, 0);
        controls.Children.Add(RoundButton("\uE892", L.T("Önceki"), 32, false, () => _ = _media.PreviousAsync()));
        controls.Children.Add(play);
        controls.Children.Add(RoundButton("\uE893", L.T("Sonraki"), 32, false, () => _ = _media.NextAsync()));
        Grid.SetColumn(controls, 2);
        head.Children.Add(controls);

        var timeline = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        timeline.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        timeline.ColumnDefinitions.Add(new ColumnDefinition());
        timeline.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var elapsed = new TextBlock { FontSize = 11, Opacity = .75, MinWidth = 34, VerticalAlignment = VerticalAlignment.Center };
        var duration = new TextBlock { FontSize = 11, Opacity = .75, MinWidth = 34, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        // Widget'taki dalgalı çubuk: tıkla ya da sürükle, ok tuşlarıyla beşer saniye.
        var seek = new WaveBar();
        var seekArea = new Border
        {
            Margin = new Thickness(8, 0, 8, 0), Padding = new Thickness(0, 3, 0, 3), Child = seek,
            Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = true,
        };
        Grid.SetColumn(seekArea, 1);
        Grid.SetColumn(duration, 2);
        timeline.Children.Add(elapsed);
        timeline.Children.Add(seekArea);
        timeline.Children.Add(duration);

        var stack = new StackPanel { Width = width - 32, Margin = new Thickness(16, 14, 16, 12) };
        _playerNote = new TextBlock { FontSize = 12, Margin = new Thickness(0, 0, 0, 8), TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, Visibility = Visibility.Collapsed };
        _playerNote.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        stack.Children.Add(_playerNote);
        stack.Children.Add(head);
        stack.Children.Add(timeline);
        var lyric = new TextBlock
        {
            FontSize = 14, FontWeight = FontWeights.SemiBold, Height = 20, Margin = new Thickness(0, 6, 0, 0),
            TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        stack.Children.Add(lyric);

        // Albümün rengi kapağın arkasından yayılır.
        var near = new GradientStop(Colors.Transparent, 0);
        var glow = new Border
        {
            CornerRadius = new CornerRadius(23), IsHitTestVisible = false,
            Background = new RadialGradientBrush(new GradientStopCollection { near, new(Colors.Transparent, 1) })
            {
                Center = new Point(.08, .3), GradientOrigin = new Point(.08, .3), RadiusX = .62, RadiusY = 1.1,
            },
        };
        var layers = new Grid();
        layers.Children.Add(glow);
        layers.Children.Add(stack);
        var pin = new Button
        {
            Style = (Style)FindResource("IconButton"), Width = 24, Height = 24, FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 8, 7),
        };
        layers.Children.Add(pin);
        void ShowPin()
        {
            pin.Content = _pinPlayer ? "\uE77A" : "\uE718";
            pin.ToolTip = L.T(_pinPlayer ? "Sabitlemeyi kaldır" : "Kartı sabitle");
            pin.Opacity = _pinPlayer ? 1 : .6;
        }
        ShowPin();

        static string Time(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        bool dragging = false;
        void SeekTo(double ratio)
        {
            if (_snapshot is { CanSeek: true } track)
                _ = _media.SeekAsync(track.Start + track.Duration * Math.Clamp(ratio, 0, 1));
        }
        double Ratio(MouseEventArgs e) => seek.ActualWidth <= 0 ? 0 : Math.Clamp(e.GetPosition(seek).X / seek.ActualWidth, 0, 1);
        seekArea.MouseLeftButtonDown += (_, e) =>
        {
            if (_snapshot is not { CanSeek: true }) return;
            dragging = true;
            seekArea.CaptureMouse();
            seek.Value = Ratio(e) * 100;
            e.Handled = true;
        };
        seekArea.MouseMove += (_, e) => { if (dragging) seek.Value = Ratio(e) * 100; };
        seekArea.MouseLeftButtonUp += (_, e) =>
        {
            if (!dragging) return;
            dragging = false;
            var ratio = Ratio(e);
            // Açılır pencere yakalamayı kendisi tutar; bırakmak yerine ona geri verilir.
            Mouse.Capture(_player?.Child, CaptureMode.SubTree);
            SeekTo(ratio);
        };
        seekArea.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right) || _snapshot is not { CanSeek: true } track || track.Duration <= TimeSpan.Zero) return;
            SeekTo((track.CurrentPosition.TotalSeconds + (e.Key == Key.Left ? -5 : 5)) / track.Duration.TotalSeconds);
            e.Handled = true;
        };

        Color? shown = null;
        void Tint(Color color)
        {
            if (shown == color) return;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            foreach (Rectangle bar in wave.Children) bar.Fill = brush;
            seek.Resources["Accent"] = brush;
            seek.InvalidateVisual();
            var soft = Color.FromArgb(0x52, color.R, color.G, color.B);
            if (shown is not null && SystemParameters.ClientAreaAnimation)
                near.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(soft, TimeSpan.FromMilliseconds(400)));
            else near.Color = soft;
            shown = color;
        }

        _refreshPlayer = () =>
        {
            if (_snapshot is not { } track) return;
            if (SystemParameters.ClientAreaAnimation && title.Text.Length>0 &&
                (title.Text!=track.Title || artist.Text!=track.Artist))
            {
                var fade=new DoubleAnimation(.35,1,TimeSpan.FromMilliseconds(200))
                { EasingFunction=new QuadraticEase { EasingMode=EasingMode.EaseOut }, FillBehavior=FillBehavior.Stop };
                fade.Freeze();
                cover.BeginAnimation(OpacityProperty,fade);
                text.BeginAnimation(OpacityProperty,fade);
            }
            art.Source = track.Art;
            art.Visibility = track.Art == null ? Visibility.Collapsed : Visibility.Visible;
            placeholder.Visibility = track.Art == null ? Visibility.Visible : Visibility.Collapsed;
            Tint(AlbumTint(track.Art));
            elapsed.Text = Time(track.CurrentPosition);
            duration.Text = Time(track.Duration);
            title.Text = track.Title;
            artist.Text = track.Artist;
            ((TextBlock)play.Content).Text = track.IsPlaying ? "\uE769" : "\uE768";
            seek.Playing = track.IsPlaying;
            seekArea.IsEnabled = track.CanSeek;
            if (!dragging) seek.Value = track.Duration > TimeSpan.Zero ? track.CurrentPosition / track.Duration * 100 : 0;
        };
        UpdatePlayer();

        var popup = _player = _openPopup = Popup(_items["media"], layers);
        void Pin()
        {
            popup.StaysOpen = _pinPlayer;
            // Sabit kartı başka açılır pencereler kapatmaz.
            if (_pinPlayer) { if (_openPopup == popup) _openPopup = null; }
            else _openPopup = popup;
        }
        pin.Click += (_, _) => { _pinPlayer = !_pinPlayer; ShowPin(); Pin(); };
        var card = (GlassBorder)popup.Child;
        // Açılır pencere, ölçeklenen kartı değil sabit bir kabı ölçer; yoksa animasyonun küçük hâline göre
        // konumlanıp sağa doğru büyür.
        popup.Child = null;
        var host = new Grid { Children = { card } };
        popup.Child = host;
        bool inPlace = FitsInBar(width);
        card.CornerRadius = new CornerRadius(24);
        card.Padding = new Thickness(0);
        popup.VerticalOffset = 0;
        popup.Placement = PlacementMode.Custom;
        popup.CustomPopupPlacementCallback = (p, t, _) =>
            [new CustomPopupPlacement(new Point((t.Width - p.Width) / 2, inPlace ? 0 : t.Height * 1.25), PopupPrimaryAxis.Horizontal)];
        AttachLyricLine(lyric, popup, UpdatePlayer);
        popup.Closed += (_, _) =>
        {
            seek.Playing = false;
            if (_player == popup) { _player = null; _refreshPlayer = null; }
            if (_openPopup == popup) _openPopup = null;
            _playerClosedAt = Environment.TickCount64;
        };
        layers.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) popup.IsOpen = false; };
        if (SystemParameters.ClientAreaAnimation)
        {
            // Kapsülün kendisi büyüyormuş gibi: kapsül ölçüsünden başlar.
            var scale = new ScaleTransform();
            card.RenderTransformOrigin = new Point(.5, 0);
            card.RenderTransform = scale;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var time = TimeSpan.FromMilliseconds(245);
            card.BeginAnimation(OpacityProperty,new DoubleAnimation(.45,1,TimeSpan.FromMilliseconds(145))
                { EasingFunction=ease, FillBehavior=FillBehavior.Stop });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(Math.Clamp(_items["media"].ActualWidth / width, .4, 1), 1, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(.56, 1, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }
        popup.IsOpen = true;
        if (_pinPlayer) Pin();
    }

    private long _playerClosedAt = -1000;

    /// <summary>Kart yan kapsüllere değmeden çubuğun yerinde açılabiliyor mu; yoksa altına açılır.</summary>
    private bool FitsInBar(double width)
    {
        double center = ActualWidth / 2;
        double left = _layoutLeft?.Parent is FrameworkElement { IsVisible: true } l
            ? l.TranslatePoint(new Point(l.ActualWidth, 0), this).X : 0;
        double right = _rightShell.IsVisible ? _rightShell.TranslatePoint(new Point(), this).X : ActualWidth;
        return width + 2 <= 2 * (Math.Min(center - left, right - center) - 8);
    }

    // ---- Etkin uygulamanın simgesi ----

    private readonly Image _appIcon = new() { Width = 16, Height = 16, Margin = new Thickness(0, 0, 7, 0), Visibility = Visibility.Collapsed };
    private string? _appIconPath;

    private void ShowAppIcon(string? path)
    {
        if (path == _appIconPath) return;
        _appIconPath = path;
        _appIcon.Source = path == null ? null : DeskWidgets.Docking.ShellIcon.Get(path);
        _appIcon.Visibility = _appIcon.Source == null ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- Etkinlik balonu ----

    /// <summary>Balonun kapsülü kaydırmadan sağında durduğu yatay uzaklık; yer yoksa boş.</summary>
    private double? BubbleOffset(bool needsMusic = true)
    {
        var media = _items["media"];
        if (media.Parent is not Grid grid) return null;
        // Müzik alanı gizliyken (ör. odak modu) geri sayım balonu ortada durur.
        if (!media.IsVisible)
            return !needsMusic && Math.Max(_layoutLeft?.ActualWidth ?? 0, _rightShell.ActualWidth) + BubbleSize / 2 + 8 <= grid.ActualWidth / 2 ? 0 : null;
        if (needsMusic && _snapshot == null) return null;
        // Genişletilmiş kart balonun üstüne açılır; sağ kapsüle taşmaması için yer değiştirmez.
        double right = _rightShell.IsVisible ? _rightShell.ActualWidth : 0;
        // Sağ kapsül genişse müzik alanı balona yer açacak kadar daralır; okunmayacak kadar daralacaksa balon çıkmaz.
        double width = Math.Min(media.ActualWidth, 2 * (grid.ActualWidth / 2 - right - BubbleGap - BubbleSize - 8));
        return width >= Math.Min(NarrowestMedia, media.ActualWidth) ? width / 2 + BubbleGap + BubbleSize / 2 : null;
    }

    private void PlaceBubble()
    {
        if (_bubble == null) return;
        if (BubbleOffset(!_bubbleTimer) is not { } offset) { RemoveBubble(); return; }
        var media = _items["media"];
        double width = 2 * (offset - BubbleGap - BubbleSize / 2);
        if (media.IsVisible && width < media.ActualWidth - .5) media.MaxWidth = width;
        ((TranslateTransform)_bubble.RenderTransform).X = offset;
        SyncBubble();
    }

    /// <summary>Genişleyen bildirim kartı balonun yerini kaplar; o sürede balon gizlenir.</summary>
    private void SyncBubble()
    {
        if (_bubble != null) _bubble.Visibility = _eventKey == null ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>
    /// Müzik açıkken indirme ya da raf aktarımını kapsülü kapatmadan gösterir.
    /// Balon gösterilemiyorsa false döner ve etkinlik kapsülün içinde görünür.
    /// </summary>
    private bool TickBubble()
    {
        var settings = _manager.Settings;
        DownloadJob? job = null;
        if (IslandEvents.Enabled(settings, "download"))
            foreach (var candidate in Downloader.Jobs)
                if (!candidate.Finished) { job = candidate; break; }
        var session = IslandEvents.Enabled(settings, "shelf") ? ShelfTransferSession.For(settings) : null;
        var transfer = session?.Busy == true ? session.Progress : null;

        if (job == null && transfer == null)
        {
            // Aktarım yoksa balon geri sayımı gösterir; diğer etkinlikleri engellemez.
            if (_bubble == null || _bubbleTimer) { TickTimerBubble(); return false; }
            long now = Environment.TickCount64;
            if (_bubbleDoneAt == 0)
            {
                _bubbleDoneAt = now + 1800;
                _bubbleIcon!.Text = "\uE8FB";
                _bubbleRing!.Set(100);
                _bubble.ToolTip = L.T(_bubbleDownload ? "İndirme tamamlandı" : "Raf aktarımı sona erdi");
            }
            else if (now >= _bubbleDoneAt) RemoveBubble();
            return _bubble != null;
        }

        if (BubbleOffset() is null) { RemoveBubble(); return false; }
        if (_bubbleTimer) RemoveBubble();
        if (_bubble == null) BuildBubble();
        _bubbleDoneAt = 0;
        _bubbleDownload = job != null;
        _bubbleIcon!.Text = job != null ? "\uE896" : "\uE8B7";
        _bubbleRing!.Set(job?.Percent ?? transfer!.Percent);
        _bubble!.ToolTip = job != null
            ? (job.Percent is > 0 and < 100 ? job.Status : L.T("İndiriliyor…"))
            : L.T("Raf aktarımı") + $"  {transfer!.Percent:0}%  ·  {transfer.Processed}/{transfer.Total}";
        PlaceBubble();
        return true;
    }

    private void TickTimerBubble()
    {
        var now = DateTime.Now;
        if (!IslandEvents.Enabled(_manager.Settings, "timer") || LiveTimers.Next(now) is not { } timer || BubbleOffset(false) is null)
        {
            if (_bubbleTimer) RemoveBubble();
            return;
        }
        if (_bubble == null)
        {
            _bubbleTimer = true;
            BuildBubble();
            _bubbleIcon!.FontFamily = (FontFamily)FindResource("UiFont");
            _bubbleIcon.FontSize = 11.5;
            _bubbleIcon.FontWeight = FontWeights.SemiBold;
        }
        var left = timer.End - now;
        _bubbleIcon!.Text = LiveTimers.Short(left);
        _bubbleRing!.Set(timer.Total > TimeSpan.Zero ? 100 * (1 - left / timer.Total) : 0);
        _bubble!.ToolTip = $"{timer.Title}  ·  {(int)left.TotalMinutes:00}:{left.Seconds:00}";
        PlaceBubble();
    }

    private void BuildBubble()
    {
        _bubbleRing = NewRing("#55F5BD", BubbleSize - 4, 2.2);
        _bubbleRing.Margin = new Thickness(0);
        _bubbleIcon = Glyph("\uE896");
        _bubbleIcon.HorizontalAlignment = HorizontalAlignment.Center;
        var face = new Grid();
        face.Children.Add(_bubbleRing);
        face.Children.Add(_bubbleIcon);
        var shell = Glass.Capsule(face);
        shell.Padding = new Thickness(0);
        shell.CornerRadius = new CornerRadius(BubbleSize / 2);
        _bubble = new Grid
        {
            Width = BubbleSize, Height = BubbleSize, Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = new TranslateTransform(),
        };
        _bubble.Children.Add(shell);
        _bubble.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (_bubbleTimer) ShowEvent("timer", _bubble?.ToolTip as string ?? "", null);
            else if (_bubbleDownload) DownloadWindow.Open(_manager);
        };
        ((Grid)_items["media"].Parent).Children.Add(_bubble);
        if (SystemParameters.ClientAreaAnimation)
            _bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { FillBehavior = FillBehavior.Stop });
    }

    private void RemoveBubble()
    {
        if (_bubble == null) return;
        ((Grid)_bubble.Parent).Children.Remove(_bubble);
        _bubble = null;
        _bubbleRing = null;
        _bubbleIcon = null;
        _bubbleDoneAt = 0;
        _bubbleTimer = false;
        UpdateResponsiveLayout(); // Müzik alanı eski genişliğine döner.
    }
}

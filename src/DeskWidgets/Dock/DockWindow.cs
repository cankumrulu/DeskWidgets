using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Docking;

/// <summary>macOS tarzı Dock: sabitlenen uygulamalar, açık olanlar, fare yaklaşınca büyüyen ikonlar.</summary>
public sealed partial class DockWindow : Window
{
    private double Magnify => DockBehavior.Magnification(_manager.Settings);
    private int BottomGap => DockBehavior.BottomGap(_manager.Settings);
    private const string ReorderFormat = "DeskWidgets.DockSlot";
    private const string RecycleBin = "::{645FF040-5081-101B-9F08-00AA002F954E}";

    private double IconSize => Math.Clamp(_manager.Settings.DockIconSize, 32, 64);
    private double Slot => IconSize + 12;
    private double Reach => Slot * 1.9;

    private sealed record Entry(DockItem? Pinned, RunningApp? Running)
    {
        public string Name => Pinned?.Label ?? Running!.Name;
    }

    /// <summary>Ekrandaki bir ikon. Açık/kapalı durumu değişince ikon yeniden oluşturulmaz, yalnızca güncellenir.</summary>
    private sealed class DockSlot(Entry entry, FrameworkElement holder, FrameworkElement art, Border dot)
    {
        public Entry Entry { get; set; } = entry;
        public FrameworkElement Holder { get; } = holder;
        public FrameworkElement Art { get; } = art;
        public Border Dot { get; } = dot;
        public Color? Tint { get; } = art is Image { Source: System.Windows.Media.Imaging.BitmapSource src } ? Glass.IconColor(src) : null;
        public bool Lit { get; set; }
        public bool Bouncing { get; set; }
    }

    private readonly WidgetManager _manager;
    private readonly DockAppTracker _applications = new();
    private readonly HashSet<string> _exitingApps = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<DockSlot> _slots = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly StackPanel _icons = new() { Orientation = Orientation.Horizontal };
    private readonly Grid _root = new() { RenderTransform = new TranslateTransform() };
    private readonly DockVisibilityDelay _visibilityDelay = new();
    private readonly long _startedAt = Stopwatch.GetTimestamp();
    private sealed class ZoomSlot(FrameworkElement element)
    {
        public readonly FrameworkElement Element = element;
        public readonly MatrixTransform Transform = new();
        public double Growth;
    }
    private readonly List<ZoomSlot> _scalers = new();
    private readonly ScaleTransform _glassWidth = new();
    private readonly ScaleTransform _contentWidth = new();
    private double _zoomExtra;
    private string _signature = "";
    private double _desiredWidth = 400;
    private int _ticks;
    private bool _hidden;
    private bool _peek;

    /// <summary>Tur Dock'u gösterirken otomatik gizlemeyi geçici olarak durdurur.</summary>
    public void Peek(bool show)
    {
        _peek = show;
        _visibilityDelay.Reset();
        if (show) SetHidden(false);
    }

    /// <summary>Görünür haldeki rafın ekranın altından yüksekliği.</summary>
    public double ShelfHeight => IconSize + 28 + BottomGap;
    internal FrameworkElement OnboardingShelf => (FrameworkElement)_root.Children[0];
    private IntPtr _lastActive;
    private DockPreview? _preview;
    private DockSlot? _hovered;
    private int _hoverTicks, _awayTicks;
    private (DockSlot Slot, Point At)? _pressed;
    private bool _dragging;
    private Image? _trash;
    private bool _trashFull;

    public DockWindow(WidgetManager manager)
    {
        _manager = manager;

        Title = L.T("DeskWidgets Dock");
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Width = 400;
        AllowDrop = true;

        // İkonlar büyütme boyutuna indirilmiş olarak gelir; kalan küçültme yumuşak kalsın.
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(_icons, BitmapScalingMode.HighQuality);

        var shelf = new GlassBorder
        {
            Child = _icons,
            CornerRadius = new CornerRadius(24),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 6, 12, 4),
            Margin = new Thickness(0, 0, 0, 6),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        shelf.SetResourceReference(Border.BackgroundProperty, "GlassSurface");
        shelf.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        shelf.RenderTransformOrigin = _icons.RenderTransformOrigin = new Point(.5, .5);
        shelf.RenderTransform = _glassWidth;
        _icons.RenderTransform = _contentWidth;
        _root.Children.Add(shelf);
        Content = _root;

        shelf.MouseMove += (_, e) => Zoom(e.GetPosition(_icons).X);
        shelf.MouseLeave += (_, _) => Zoom(null);
        Drop += OnDrop;
        // Basılan ikon sürüklenir; fare hızlı çekilince altına gelen başka ikon değil.
        PreviewMouseMove += (_, e) => StartDrag(e);
        DragLeave += (_, _) => Highlight(null);
        DragOver += (_, e) =>
        {
            Highlight(e.Data.GetData(ReorderFormat) is DockSlot moving ? GroupTarget(moving,e) : null);
            e.Effects = e.Data.GetDataPresent(ReorderFormat) ? DragDropEffects.Move
                : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
            e.Handled = true;
        };

        SourceInitialized += (_, _) =>
        {
            // Tıklayınca odağı çalmasın; Alt+Tab'da görünmesin.
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x80 | 0x08000000);
        };
        Loaded += async (_, _) =>
        {
            if (_manager.Settings.DockItems is null) await CreateDefaultsAsync();
            if (_closed) return;
            Refresh();
            _timer.Start();
        };
        _edge.Tick += (_, _) =>
        {
            if (_hidden && IsVisible && DockBehavior.ShowDelay(_manager.Settings) == 0 && IsMouseNear())
            {
                _visibilityDelay.Reset();
                SetHidden(false);
            }
        };
        _timer.Tick += (_, _) => Tick();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        _manager.Changed += Refresh;
        PanelWindow.PresenceChanged += Refresh;
        Closed += (_, _) =>
        {
            _closed = true;
            CloseFan();
            _edge.Stop();
            _timer.Stop();
            ClosePreview();
            _manager.Changed -= Refresh;
            PanelWindow.PresenceChanged -= Refresh;
        };
    }

    private async Task CreateDefaultsAsync()
    {
        var apps = await AppIndex.GetAsync();
        var wanted = new[]
        {
            new[] { "Dosya Gezgini", "File Explorer" },
            new[] { "Opera GX tarayıcı", "Google Chrome", "Firefox", "Microsoft Edge" },
            new[] { "Spotify" },
            new[] { "Not Defteri", "Notepad" },
            new[] { "Ayarlar", "Settings" },
        };
        _manager.Settings.DockItems = wanted
            .Select(names => names.Select(n => apps.FirstOrDefault(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase)))
                .FirstOrDefault(a => a is not null))
            .OfType<InstalledApp>()
            .Select(a => new DockItem(a.Name, a.Id))
            .ToList();
        _manager.Save();
    }

    // ---- İçerik ----

    private List<Entry> Entries()
    {
        var running = _running.ToList();
        var entries = new List<Entry>();
        foreach (var item in _manager.Settings.DockItems ?? new())
        {
            var match = item.Children != null ? null : running.FirstOrDefault(app => Matches(item, app));
            if (match is not null) running.Remove(match);
            entries.Add(new Entry(item, match));
        }
        entries.AddRange(running.Where(app => DockBehavior.ShowUnpinned(app, _manager.Settings.DockShowBackgroundApps))
            .Select(app => new Entry(null, app)));
        // Kendi pencerelerimiz taranmaz; yalnızca ayarlar penceresi geçici bir girdi alır.
        if (PanelWindow.DockApp is { } settings) entries.Add(new Entry(null, settings));
        return entries;
    }

    private static readonly Dictionary<string, string> Targets = new();

    /// <summary>
    /// Uygulama listesindeki kimliğin açtığı .exe. Bazı uygulamaların (ör. Opera) penceresi kimlik bildirmez,
    /// yalnızca .exe yolundan tanınır.
    /// </summary>
    private static string TargetPath(string id)
    {
        if (Targets.TryGetValue(id, out var cached)) return cached;
        string target = "";
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
            var item = shell.NameSpace("shell:AppsFolder")?.ParseName(id);
            if (item is not null) target = item.ExtendedProperty("System.Link.TargetParsingPath") as string ?? "";
        }
        catch (COMException ex)
        {
            Logger.Error("Uygulama yolu okunamadı", ex);
        }
        return Targets[id] = target;
    }

    private static bool Matches(DockItem item, RunningApp app) =>
        (app.ExePath.Length > 0 && TargetPath(item.Id).Equals(app.ExePath, StringComparison.OrdinalIgnoreCase)) ||
        item.Id.Equals(app.Key, StringComparison.OrdinalIgnoreCase) ||
        item.Id.Equals(app.ExePath, StringComparison.OrdinalIgnoreCase) ||
        item.Label.Equals(app.Name, StringComparison.OrdinalIgnoreCase) ||
        (item.Id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && app.ExePath.Length > 0 &&
         Path.GetFileName(item.Id).Equals(Path.GetFileName(app.ExePath), StringComparison.OrdinalIgnoreCase));

    private readonly DispatcherTimer _edge = new(System.Windows.Threading.DispatcherPriority.Input)
        { Interval = TimeSpan.FromMilliseconds(40) }; // Gizli Dock'ta kenarı yoklar; 40 ms gecikme fark edilmez.
    private List<RunningApp> _running = new();
    private bool _scanning, _rescan, _closed;

    private void Refresh()
    {
        ApplyEntries();
        Scan();
    }

    private async void Scan()
    {
        if (_closed) return;
        if (_scanning) { _rescan = true; return; }
        _scanning = true;
        try
        {
            var pins = StartPanel.Flatten(_manager.Settings.DockItems ?? new()).ToArray();
            var paths = pins.Select(p => p.Id).Distinct().ToDictionary(id => id,
                id => Path.IsPathFullyQualified(id) ? id : TargetPath(id));
            var result = await Task.Run(() => (_applications.Read(pins, id => paths[id]), TrashCount()));
            await Dispatcher.InvokeAsync(() =>
            {
                if (_closed || _rescan) return;
                _running = result.Item1;
                RememberActive();
                if (!_dragging && Mouse.LeftButton != MouseButtonState.Pressed) ApplyEntries();
                UpdateTrash(result.Item2 > 0);
            }, System.Windows.Threading.DispatcherPriority.Background);
        }
        catch (Exception ex) { Logger.Error("Dock uygulama taraması", ex); }
        finally
        {
            if (!Dispatcher.HasShutdownStarted) _ = Dispatcher.InvokeAsync(() =>
            {
                _scanning = false;
                if (_rescan) { _rescan = false; Scan(); }
            });
        }
    }

    private void ApplyEntries()
    {
        if (_dragging) return;
        ((FrameworkElement)_root.Children[0]).Margin = new Thickness(0, 0, 0, BottomGap);
        if (!_manager.Settings.DockAutoHide && !FocusMode.Active) { _visibilityDelay.Reset(); SetHidden(false); }
        var entries = Entries();
        var active = GetForegroundWindow();
        var signature = _manager.Settings.DockShowRecent + ":" + IconSize + ":" + Magnify + ":" + BottomGap + "|" + string.Join("|", entries.Select(e => e.Pinned?.Id ?? "~" + e.Running!.Key));
        if (signature == _signature)
        {
            for (int i = 0; i < entries.Count; i++) Update(_slots[i], entries[i], active);
            return;
        }
        _signature = signature;
        ClosePreview();
        _hovered = null;
        CloseFan();
        _lit = null;
        _slots.Clear();
        _icons.Children.Clear();
        _scalers.Clear();
        _zoomExtra = 0;
        _glassWidth.ScaleX = _contentWidth.ScaleX = 1;
        Height = IconSize * (1 + Magnify) + 52 + BottomGap;
        if (_hidden)
        {
            var translation = (TranslateTransform)_root.RenderTransform;
            translation.BeginAnimation(TranslateTransform.YProperty, null);
            translation.Y = Height + 20;
        }

        _icons.Children.Add(StartButton());
        foreach (var entry in entries)
            _icons.Children.Add(ItemView(entry, active));
        if (_manager.Settings.DockShowRecent) _icons.Children.Add(RecentButton());
        else _recent.Clear();
        _icons.Children.Add(DownloadsButton());
        _icons.Children.Add(TrashButton());

        _desiredWidth = _icons.Children.Count * Slot * 1.2 + 160;
        Place();
    }

    /// <summary>İkon ve altındaki noktadan oluşan, fare yaklaşınca büyüyen kutu.</summary>
    private Grid Holder(FrameworkElement art, Border dot, string? tip)
    {
        var holder = new Grid
        {
            Width = Slot, Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = tip,
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        ToolTipService.SetPlacement(holder, System.Windows.Controls.Primitives.PlacementMode.Top);
        ToolTipService.SetInitialShowDelay(holder, 150);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 1) };
        holder.PreviewMouseLeftButtonDown += (_, _) => stack.Opacity = .72;
        holder.PreviewMouseLeftButtonUp += (_, _) => stack.Opacity = 1;
        holder.MouseLeave += (_, _) => stack.Opacity = 1;
        stack.Children.Add(art);
        stack.Children.Add(dot);
        holder.Children.Add(stack);

        var slot = new ZoomSlot(holder);
        holder.RenderTransformOrigin = new Point(.5, 1);
        holder.RenderTransform = slot.Transform;
        _scalers.Add(slot);
        return holder;
    }

    private static Border Dot() => new() { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 3, 0, 0) };

    /// <summary>Görev çubuğu gizliyken Başlat menüsüne fareyle ulaşmak için.</summary>
    private FrameworkElement StartButton()
    {
        var logo = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2, Columns = 2 };
        for (int i = 0; i < 4; i++)
        {
            var tile = new Border { Margin = new Thickness(1.5), CornerRadius = new CornerRadius(2) };
            tile.SetResourceReference(Border.BackgroundProperty, "Accent");
            logo.Children.Add(tile);
        }
        var art = new Border { Width = IconSize, Height = IconSize, Padding = new Thickness(IconSize * 0.13), Child = logo };
        var holder = Holder(art, Dot(), L.T("Başlat"));
        holder.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            // Windows tuşu panele bağlandıysa Dock düğmesi de onu açar.
            if (_manager.Settings.StartWinKey)
            {
                StartPanel.Toggle();
                return;
            }
            const byte windows = 0x5B;
            keybd_event(windows, 0, 0, UIntPtr.Zero);
            keybd_event(windows, 0, 0x2, UIntPtr.Zero);
        };
        return holder;
    }

    /// <summary>İkon, üzerine gelince ulaştığı en büyük boyuta göre hazırlanır.</summary>
    private System.Windows.Media.Imaging.BitmapSource? Art(System.Windows.Media.Imaging.BitmapSource? icon) => ShellIcon.Fit(icon, IconSize * (1 + Magnify));

    private FrameworkElement TrashButton()
    {
        _trash = new Image { Source = Art(ShellIcon.Get(RecycleBin, fresh: true)), Width = IconSize, Height = IconSize };
        var holder = Holder(_trash, Dot(), L.T("Geri Dönüşüm Kutusu"));
        holder.MouseLeftButtonUp += (_, _) => OpenTrash();
        holder.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            var menu = Menu(holder);
            Add(menu, L.T("Aç"), OpenTrash);
            // Windows kendi onay penceresini gösterir.
            Add(menu, L.T("Boşalt…"), () =>
            {
                SHEmptyRecycleBin(IntPtr.Zero, null, 0);
                Scan();
            });
            Open(menu, holder);
        };
        return holder;
    }

    private static void OpenTrash() => Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });

    private void UpdateTrash(bool full)
    {
        if (_trash is null || full == _trashFull) return;
        _trashFull = full;
        _trash.Source = Art(ShellIcon.Get(RecycleBin, fresh: true));
    }

    private static long TrashCount()
    {
        var info = new RecycleInfo { Size = Marshal.SizeOf<RecycleInfo>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? info.Items : 0;
    }

    private FrameworkElement ItemView(Entry entry, IntPtr active)
    {
        var id = entry.Pinned?.Id ?? entry.Running!.Key;
        var image = entry.Pinned?.Children != null ? null : ShellIcon.Get(File.Exists(id) || Directory.Exists(id) ? id : $"shell:AppsFolder\\{id}")
                    ?? (entry.Running is { ExePath.Length: > 0 } running ? ShellIcon.Get(running.ExePath) : null);

        FrameworkElement art = image is null
            ? new TextBlock
            {
                Text = "\uE71D", FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = IconSize * 0.65,
                Foreground = ThemeService.Ink, Width = IconSize, Height = IconSize, TextAlignment = TextAlignment.Center,
            }
            : new Image { Source = Art(image), Width = IconSize, Height = IconSize };
        art.RenderTransform = new TranslateTransform();

        var dot = Dot();
        if (entry.Pinned?.Children is { } children) art = GroupArt(children);
        var holder = Holder(art, dot, null);
        if (art is Image icon) Reflect(holder,icon);
        var slot = new DockSlot(entry, holder, art, dot);
        _slots.Add(slot);
        Update(slot, entry, active);

        holder.MouseEnter += (_, _) =>
        {
            if (_hovered != slot) ClosePreview();
            _hovered = slot;
            _hoverTicks = 0;
        };
        // Basılma hissi: animasyonsuz, anında.
        holder.PreviewMouseLeftButtonDown += (_, e) => { _pressed = (slot, e.GetPosition(this)); art.Opacity = .65; };
        holder.PreviewMouseLeftButtonUp += (_, _) => art.Opacity = 1;
        holder.MouseLeave += (_, _) => art.Opacity = 1;
        holder.MouseLeftButtonUp += (_, _) =>
        {
            _pressed = null;
            ClosePreview();
            _hovered = null;
            Activate(slot);
        };
        holder.MouseRightButtonUp += (_, e) =>
        {
            ClosePreview();
            _hovered = null;
            ShowMenu(slot.Entry, holder);
            e.Handled = true;
        };
        return holder;
    }

    private void Update(DockSlot slot, Entry entry, IntPtr activeWindow)
    {
        slot.Entry = entry;
        bool active = entry.Running?.Windows.Contains(activeWindow) == true;
        bool background = entry.Running is { Windows.Count: 0 };
        if ((background || entry.Running is null) && _hovered == slot) ClosePreview();
        slot.Dot.Width = active ? IconSize * .72 : background ? 6 : 4;
        slot.Dot.Height = background ? 6 : 4;
        slot.Dot.Margin = new Thickness(0, background ? 3 : 5, 0, 0);
        slot.Dot.CornerRadius = new CornerRadius(background ? 3 : 2);
        slot.Dot.BorderThickness = new Thickness(background ? 1.3 : 0);
        slot.Dot.BorderBrush = ThemeService.Tone("#B0FFFFFF");
        if (active && !slot.Lit)
        {
            var color = slot.Tint ?? ((SolidColorBrush)FindResource("Accent")).Color;
            var highlight = Glass.Mix(color,Colors.White,.32);
            var fill = new LinearGradientBrush(new GradientStopCollection
            {
                new(color,0), new(highlight,.5), new(color,1)
            },0);
            fill.Freeze();
            slot.Dot.Background = fill;
            // Only the tiny indicator gets a glow, never the complete shelf.
            slot.Dot.Effect = new System.Windows.Media.Effects.DropShadowEffect
                { Color = color, ShadowDepth = 0, BlurRadius = 8, Opacity = .82 };
            if (SystemParameters.ClientAreaAnimation)
            {
                var scale = new ScaleTransform();
                slot.Dot.RenderTransformOrigin = new Point(.5,.5);
                SlideLight(slot,scale);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(.22,1,TimeSpan.FromMilliseconds(190))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
            }
        }
        if (!active)
        {
            if (slot.Lit) { slot.Dot.Effect = null; slot.Dot.RenderTransform = Transform.Identity; }
            slot.Dot.Background = entry.Running is null || background ? Brushes.Transparent : ThemeService.Tone("#D8FFFFFF");
        }
        slot.Lit = active;
        // Açık uygulamada ad yerine pencere önizlemesi çıkıyor.
        slot.Holder.ToolTip = background ? L.F($"{entry.Name} · Arka planda çalışıyor") : entry.Running is null ? entry.Name : null;
        if (entry.Running is not null && slot.Bouncing)
        {
            slot.Bouncing = false;
            slot.Art.RenderTransform.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }

    // ---- Sürükleyip sıralama ----

    private void StartDrag(MouseEventArgs e)
    {
        if (_pressed is not var (slot, start) || e.LeftButton != MouseButtonState.Pressed) return;
        if (slot.Entry.Running?.Key == PanelWindow.DockKey) return; // Geçici girdi sıralanmaz ve sabitlenmez.
        var moved = e.GetPosition(this) - start;
        if (Math.Abs(moved.X) < 8 && Math.Abs(moved.Y) < 8) return;

        _pressed = null;
        _dragging = true;
        ClosePreview();
        slot.Holder.Opacity = 0.4;
        try
        {
            DragDrop.DoDragDrop(slot.Holder, new DataObject(ReorderFormat, slot), DragDropEffects.Move);
        }
        finally
        {
            Highlight(null);
            slot.Holder.Opacity = 1;
            slot.Art.Opacity = 1;
            _dragging = false;
            Refresh();
        }
    }

    /// <summary>Bırakılan yerin solunda kalan sabit ikon sayısı = yeni sıra.</summary>
    private void Reorder(DockSlot moved, DragEventArgs e)
    {
        double x = e.GetPosition(_icons).X;
        int index = _slots.Count(s => s != moved && s.Entry.Pinned is not null &&
                                      s.Holder.TranslatePoint(new Point(s.Holder.ActualWidth / 2, 0), _icons).X < x);
        var item = moved.Entry.Pinned ?? PinnedItem(moved.Entry.Running!);
        if (item is null) return;
        _dragging = false;
        Change(items =>
        {
            items.Remove(item);
            items.Insert(Math.Clamp(index, 0, items.Count), item);
        });
    }

    private static DockItem? PinnedItem(RunningApp app)
    {
        var id = app.Key.Equals(app.ExePath, StringComparison.OrdinalIgnoreCase) || ShellIcon.Get($"shell:AppsFolder\\{app.Key}") is null
            ? app.ExePath : app.Key;
        return id.Length > 0 ? new DockItem(app.Name, id) : null;
    }

    // ---- Önizleme ----

    private void TickPreview()
    {
        if (_preview is not null)
        {
            bool near = _hovered?.Holder.IsMouseOver == true || _preview.ContainsCursor();
            _awayTicks = near ? 0 : _awayTicks + 1;
            if (_awayTicks >= 3)
            {
                ClosePreview();
                _hovered = null;
            }
            return;
        }

        if (_dragging || _hovered is not { Entry.Running: { Windows.Count: > 0 } app } slot || !slot.Holder.IsMouseOver) return;
        if (++_hoverTicks < 4) return;

        ShowPreview(slot, app.Windows);
    }

    private void ShowPreview(DockSlot slot, IReadOnlyList<IntPtr> windows)
    {
        var center = slot.Holder.PointToScreen(new Point(slot.Holder.ActualWidth / 2, 0));
        var bottom = PointToScreen(new Point(0, ActualHeight - IconSize * (1 + Magnify) - 24 - BottomGap));
        var preview = new DockPreview(windows, new System.Drawing.Point((int)center.X, (int)bottom.Y));
        preview.Closed += (_, _) =>
        {
            if (_preview == preview) _preview = null;
        };
        _preview = preview;
        _awayTicks = 0;
        preview.Show();
    }

    private void ClosePreview()
    {
        var preview = _preview;
        _preview = null;
        _hoverTicks = 0;
        preview?.Close();
    }

    /// <summary>Fareye yakın ikonları büyütür; x, ikon dizisinin solundan uzaklık.</summary>
    private void Zoom(double? x)
    {
        double strength = Magnify;
        if ((x is null || strength == 0) && _zoomExtra == 0) return;

        // Use resting centres: the previous frame's expansion must not feed back into hit testing.
        double reach = Reach, extra = 0;
        foreach (var slot in _scalers)
        {
            double width = slot.Element.ActualWidth;
            double center = VisualTreeHelper.GetOffset(slot.Element).X + width / 2;
            double t = x is double px ? Math.Max(0, 1 - Math.Abs(px - center) / reach) : 0;
            slot.Growth = strength * t * t * (3 - 2 * t);
            extra += width * slot.Growth;
        }

        // Expand only the glass, then cancel that scale for its content. All slots
        // stay bottom-aligned and retain their original measure/arrange bounds.
        _zoomExtra = extra;
        double stretch = 1 + extra / Math.Max(1, OnboardingShelf.ActualWidth);
        if (_glassWidth.ScaleX != stretch)
        {
            _glassWidth.ScaleX = stretch;
            _contentWidth.ScaleX = 1 / stretch;
        }
        double offset = -extra / 2;
        foreach (var slot in _scalers)
        {
            double scale = 1 + slot.Growth;
            double added = slot.Element.ActualWidth * slot.Growth;
            var matrix = new Matrix(scale, 0, 0, scale, offset + added / 2, 0);
            if (slot.Transform.Matrix != matrix) slot.Transform.Matrix = matrix;
            offset += added;
        }
    }

    // ---- Eylemler ----

    private void Activate(DockSlot slot)
    {
        var entry = slot.Entry;
        if (entry.Pinned?.Children is { } children) { Fan(slot.Holder,children); return; }
        if (entry.Pinned is { } folder && Path.IsPathFullyQualified(folder.Id) && Directory.Exists(folder.Id))
        { FolderFan(slot.Holder,folder.Id); return; }
        // Tarama aralığında kapanmış pencereler elenir.
        var open = entry.Running?.Windows.Where(IsWindow).ToList();
        if (open is { Count: > 1 })
        {
            // Hangisine dönüleceği bilinemez: görev çubuğu gibi küçük görüntülerden seçtirilir.
            _hovered = slot;
            ShowPreview(slot, open);
            return;
        }
        if (open is { Count: 1 })
        {
            // Yalnızca gerçekten şu an öndeyse küçült. Tıklama Dock'a odak vermez.
            if (GetForegroundWindow() == open[0] && !IsIconic(open[0])) WindowArranger.Minimize(open[0]);
            else DockPreview.Bring(open[0]);
            return;
        }
        // Açılana kadar ikon zıplar.
        slot.Bouncing = true;
        slot.Art.RenderTransform.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(0, -IconSize * 0.3, TimeSpan.FromMilliseconds(280))
            {
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(6),
                EasingFunction = new QuadraticEase(),
            });
        Launch(LaunchId(entry));
    }

    private static string LaunchId(Entry entry) => entry.Pinned?.Id ??
        (entry.Running!.Key.Contains('!') ? entry.Running.Key : entry.Running.ExePath);

    private static void Launch(string id)
    {
        try
        {
            Process.Start(File.Exists(id) || Directory.Exists(id)
                ? new ProcessStartInfo(id) { UseShellExecute = true }
                : new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{id}") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Error("Dock uygulaması açılamadı", ex);
        }
    }

    private static ContextMenu Menu(UIElement anchor) =>
        new() { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };

    private static MenuItem Add(ItemsControl menu, string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
        return item;
    }

    private void Open(ContextMenu menu, FrameworkElement anchor)
    {
        // Menü dışına tıklayınca kapanabilmesi için pencerenin öne gelmesi gerekiyor.
        SetForegroundWindow(new WindowInteropHelper(this).Handle);
        menu.IsOpen = true;
        anchor.ContextMenu = menu;
    }

    private void ShowMenu(Entry entry, FrameworkElement anchor)
    {
        var menu = Menu(anchor);
        menu.Items.Add(new MenuItem { Header = entry.Name, IsEnabled = false });
        if (entry.Running is { Key: PanelWindow.DockKey })
        {
            // Yalnızca pencere kapanır; uygulamadan çıkma eylemi bu girdide yoktur.
            Add(menu, L.T("Aç / Öne getir"), () => PanelWindow.Open(_manager));
            Add(menu, L.T("Ayarları kapat"), PanelWindow.CloseOpen);
            Open(menu, anchor);
            return;
        }
        if (entry.Pinned is { } pinned)
        {
            if (pinned.Children is { } children)
                Add(menu,L.T("Grubu dağıt"),()=> Change(items => {
                    int index = items.IndexOf(pinned);
                    if (index < 0) return;
                    items.RemoveAt(index);
                    items.InsertRange(index,children);
                }));
            Add(menu, L.T("Dock'tan çıkar"), () => Change(items => items.Remove(pinned)));
            Add(menu, L.T("Sola taşı"), () => Move(pinned, -1));
            Add(menu, L.T("Sağa taşı"), () => Move(pinned, 1));
        }
        else if (PinnedItem(entry.Running!) is { } item)
        {
            Add(menu, L.T("Dock'a sabitle"), () => Change(items => items.Add(item)));
        }
        if (entry.Running is { } running)
        {
            bool background = running.Windows.Count == 0;
            if (background) menu.Items.Add(new MenuItem { Header = L.T("Arka planda çalışıyor"), IsEnabled = false });
            Add(menu, background ? L.T("Aç / Öne getir") : L.T("Yeni pencere / tekrar aç"), () => Launch(LaunchId(entry)));
            if (!background) Add(menu, L.T("Pencereyi kapat"), () =>
            {
                foreach (var window in running.Windows) WindowArranger.Close(window);
            });
            if (DockAppLifetime.CanExit(running))
            {
                var exit = Add(menu, L.T("Uygulamadan tamamen çık"), () => ExitApplication(running, entry.Name));
                exit.IsEnabled = !_exitingApps.Contains(running.ExePath);
            }
        }
        menu.Items.Add(new Separator());
        var size = new MenuItem { Header = L.T("İkon boyutu") };
        foreach (var (name, value) in new[] { ("Küçük", 36), ("Orta", 46), ("Büyük", 56) })
        {
            var option = Add(size, name, () =>
            {
                _manager.Settings.DockIconSize = value;
                _manager.Save();
                Refresh();
            });
            option.IsChecked = _manager.Settings.DockIconSize == value;
        }
        menu.Items.Add(size);
        Add(menu, L.T("Dock ayarları…"), () => PanelWindow.OpenDockSettings(_manager));
        Open(menu, anchor);
    }

    private async void ExitApplication(RunningApp app, string name)
    {
        if (!_exitingApps.Add(app.ExePath)) return;
        try
        {
            var remaining = await DockAppLifetime.RequestCloseAsync(app);
            if (!_timer.IsEnabled || remaining.Count == 0) return;
            if (!Dialogs.Confirm(null, L.T("Uygulamadan tamamen çık"),
                    L.F($"{name} hâlâ çalışıyor. Tüm süreçleri ve alt süreçleri sonlandırılsın mı?\nKaydedilmemiş işler kaybolabilir."),
                    L.T("Tamamen çık"), "Vazgeç", dangerous: true)) return;

            bool completed = await Task.Run(() =>
            {
                bool success = true;
                foreach (var process in remaining.OrderBy(process => process.Started))
                    success &= DockAppLifetime.Terminate(process);
                return success;
            });
            var stillRunning = await Task.Run(() => DockAppLifetime.Find(app));
            if (_timer.IsEnabled && (!completed || stillRunning.Count > 0))
                ToastWindow.Show(L.T("Uygulama tamamen kapatılamadı"), L.F($"{name} için bazı süreçler kapanmadı veya yeniden başladı."));
        }
        catch (Exception ex)
        {
            Logger.Error("Dock uygulamadan çıkış başarısız", ex);
            ToastWindow.Show(L.T("Uygulama kapatılamadı"), name);
        }
        finally
        {
            _exitingApps.Remove(app.ExePath);
            if (_timer.IsEnabled) Refresh();
        }
    }

    private void Move(DockItem item, int step) => Change(items =>
    {
        int index = items.IndexOf(item), target = Math.Clamp(index + step, 0, items.Count - 1);
        items.RemoveAt(index);
        items.Insert(target, item);
    });

    private void Change(Action<List<DockItem>> change)
    {
        change(_manager.Settings.DockItems ??= new());
        _manager.Save();
        _signature = "";
        Refresh();
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(ReorderFormat) is DockSlot slot)
        {
            Highlight(null);
            if (GroupTarget(slot,e)?.Entry.Pinned is { } target && slot.Entry.Pinned is { } source)
            {
                _dragging = false;
                Change(items => StartPanel.DropOn(items, source.Id, target.Id, true, "group:" + Guid.NewGuid().ToString("N")));
            }
            else Reorder(slot, e);
            return;
        }
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        Change(items =>
        {
            foreach (var file in files.Where(f => items.All(i => !i.Id.Equals(f, StringComparison.OrdinalIgnoreCase))))
                items.Add(new DockItem(Path.GetFileNameWithoutExtension(file), file));
        });
    }

    // ---- Görünürlük ----

    private void Tick()
    {
        if (_manager.Cinema)
        {
            if (IsVisible) { ClosePreview(); CloseFan(); Hide(); }
            return;
        }
        // Decide visibility once. Showing a hidden shelf before the check recreated
        // its render surface on every tick during full-screen video and games.
        bool fullscreen = FullscreenDetector.IsFullscreenAppActive(monitorDeviceName: DisplayLayout.Resolve(_manager.Settings.DockMonitor).DeviceName);
        var visibility = fullscreen ? Visibility.Hidden : Visibility.Visible;
        if (Visibility != visibility) Visibility = visibility;
        if (fullscreen)
        {
            _edge.Stop();
            _visibilityDelay.Reset();
            ClosePreview();
            return;
        }

        Place();
        if (_fan == null) TickPreview();
        var active = GetForegroundWindow();
        GetWindowThreadProcessId(active, out var processId);
        bool switched = processId != Environment.ProcessId && active != _lastActive;
        if (switched)
        {
            _lastActive = active;
            RememberActive();
            foreach (var slot in _slots) Update(slot,slot.Entry,active);
        }

        if (_ticks % 8 == 0) UpdateDownloads();
        // Tarama tüm süreçleri gezer: pencere değişince hemen, yoksa ~3 saniyede bir.
        if (_ticks++ % 24 == 0 || switched)
        {
            if (!_scanning) Scan();
            _otherCovered = _manager.Settings.DockAutoHide && _running.Any(app => app.Windows.Any(h => h != _lastActive && IsCovered(h)));
        }
        _edge.IsEnabled = _hidden && DockBehavior.ShowDelay(_manager.Settings) == 0;

        bool menuOpen = _icons.Children.OfType<FrameworkElement>().Any(c => c.ContextMenu?.IsOpen == true);
        if (!_manager.Settings.DockAutoHide && !FocusMode.Active || _peek || _fan != null || menuOpen || _dragging || _preview is not null)
        {
            _visibilityDelay.Reset();
            SetHidden(false);
        }
        else
            SetHidden(_visibilityDelay.Update(_hidden, !IsMouseNear() && (FocusMode.Active || _otherCovered || IsCovered(_lastActive)),
                Stopwatch.GetElapsedTime(_startedAt), DockBehavior.ShowDelay(_manager.Settings), DockBehavior.HideDelay(_manager.Settings)));
    }

    /// <summary>
    /// Dock'u ekranın alt kenarına, Windows görev çubuğuyla aynı bölgeye yerleştirir.
    /// Üstteki boş alan büyüme ve sıçrama animasyonları için korunur.
    /// </summary>
    private void Place()
    {
        if (PresentationSource.FromVisual(this) is null || !double.IsFinite(Height) || Height <= 0) return;
        var screen = DisplayLayout.Resolve(_manager.Settings.DockMonitor);
        var dpi = VisualTreeHelper.GetDpi(this);
        Width = Math.Min(screen.WorkingArea.Width / dpi.DpiScaleX, _desiredWidth);
        int width = (int)Math.Ceiling(Width * dpi.DpiScaleX);
        int height = (int)Math.Ceiling(Height * dpi.DpiScaleY);
        DisplayLayout.Place(this, new System.Drawing.Rectangle(
            screen.WorkingArea.Left + (screen.WorkingArea.Width - width) / 2,
            screen.Bounds.Bottom - height, width, height), resize: true);
    }

    private bool IsMouseNear()
    {
        var cursor = Forms.Cursor.Position;
        var point = PointFromScreen(new Point(cursor.X, cursor.Y));
        double half = (_icons.ActualWidth + _zoomExtra + 40) / 2, center = ActualWidth / 2;
        // Gizliyken yalnızca en alt kenar çağırır; görünürken Dock'un üstünde kalmak yeter.
        double top = _hidden ? ActualHeight - 4 : ActualHeight - ShelfHeight;
        return Math.Abs(point.X - center) <= half && point.Y >= top && point.Y <= ActualHeight;
    }

    /// <summary>Kullanılan pencere Dock'un yerini kaplıyor mu?</summary>
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out int value,int size);

    private bool IsCovered(IntPtr window)
    {
        if (window == IntPtr.Zero || !IsWindowVisible(window) || IsIconic(window)) return false;
        if (DwmGetWindowAttribute(window,14,out int cloaked,sizeof(int)) == 0 && cloaked != 0) return false;
        var name = new System.Text.StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        if (name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        if (!GetWindowRect(window, out var rect)) return false;

        var bounds = DisplayLayout.Bounds(this);
        var dpi = VisualTreeHelper.GetDpi(this);
        double half = (_icons.ActualWidth + _zoomExtra + 20) * dpi.DpiScaleX / 2;
        double center = bounds.Left + bounds.Width / 2.0, top = bounds.Bottom - (IconSize + 22 + BottomGap) * dpi.DpiScaleY;
        return rect.Bottom > top && rect.Top < bounds.Bottom && rect.Left < center + half && rect.Right > center - half;
    }

    private void SetHidden(bool hidden)
    {
        if (hidden == _hidden) return;
        _hidden = hidden;
        bool instant = DockBehavior.ShowDelay(_manager.Settings) == 0;
        _edge.IsEnabled = hidden && instant && IsVisible;
        if (!hidden && instant)
        {
            var transform = (TranslateTransform)_root.RenderTransform;
            transform.BeginAnimation(TranslateTransform.YProperty, null);
            transform.Y = 0;
            return;
        }
        ((TranslateTransform)_root.RenderTransform).BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(hidden ? Height + 20 : 0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new QuadraticEase(),
            });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect32
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RecycleInfo
    {
        public int Size;
        public long Bytes, Items;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBin(string? root, ref RecycleInfo info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBin(IntPtr window, string? root, int flags);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect32 rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
}

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Docking;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.NowPlaying;
using Windows.Devices.Radios;

namespace DeskWidgets.Core;

/// <summary>Üst çubuktan ve üst panelden açılan hızlı ayarlar paneli.</summary>
public static partial class ControlCenter
{
    /// <param name="close">Paneli kapatır (ekran araçları gibi işlemlerden önce).</param>
    /// <param name="pinWindow">Son kullanılan pencereyi üstte sabitler.</param>
    public static FrameworkElement Build(WidgetManager manager, AssistantService assistant, Action close, Action pinWindow)
    {
        // Dar ekranda sütun azalır; genişte 16 kutu 4×4 durur.
        var width = Math.Clamp(SystemParameters.WorkArea.Width - 48, 200, 360);
        var panel = new StackPanel { Width = width };
        var board = new TileBoard(manager.Settings, manager.Save);
        board.Grid.Columns = Math.Clamp((int)(width / 86), 2, 4);
        // Dışarıdan değişebilen durumlar (mikrofon, ses…) panel açıkken saniyede bir yenilenir.
        var live = new List<Action>();

        // Aç/kapa karosu: açıkken vurgu rengi, altında "Açık / Kapalı" yazar.
        Button Toggle(string id, string icon, string text, Func<bool> isOn, Action toggle, Func<bool, string>? status = null)
        {
            var tile = Tile(icon, text);
            void Refresh()
            {
                var on = isOn();
                Paint(tile, on);
                SetStatus(tile, status?.Invoke(on) ?? (on ? "Açık" : "Kapalı"));
            }
            tile.Click += (_, _) =>
            {
                toggle();
                Refresh();
            };
            Refresh();
            live.Add(Refresh);
            board.Add(id, tile);
            return tile;
        }

        // Tek seferlik işlem karosu: tıklayınca panel kapanır ve işlem yapılır.
        void Act(string id, string icon, string text, Action action, string? status = null)
        {
            var tile = Tile(icon, text);
            Paint(tile, false);
            SetStatus(tile, status);
            tile.Click += (_, _) =>
            {
                close();
                action();
            };
            board.Add(id, tile);
        }

        // Telsiz karosu: durumu Windows'tan okur; telsiz ya da erişim yoksa karo hiç görünmez.
        void Radio(string id, string icon, string text, Func<Task<bool?>> read, Func<bool, Task> write, Action? openSettings = null)
        {
            var tile = Tile(icon, text);
            bool on = false, busy = false;
            void Show()
            {
                Paint(tile, on);
                SetStatus(tile, on ? "Açık" : "Kapalı");
            }
            async Task Load()
            {
                if (await read() is not { } state)
                {
                    board.Unavailable(id);
                    return;
                }
                on = state;
                Show();
            }
            tile.Click += async (_, _) =>
            {
                if (openSettings is not null)
                {
                    close();
                    openSettings();
                    return;
                }
                if (busy) return;
                busy = true;
                tile.Opacity = 0.6;
                await write(!on);
                await Load();
                tile.Opacity = 1;
                busy = false;
            };
            Paint(tile, false);
            board.Add(id, tile);
            _ = Load();
        }

        var outputs = new DevicePicker(input: false);
        var inputs = new DevicePicker(input: true);
        if (SystemControls.MicrophoneMuted() is not null)
        {
            var mic = Toggle("mic", "\uE720", L.T("Mikrofon"), () => SystemControls.MicrophoneMuted() == false, SystemControls.ToggleMicrophone);
            mic.ToolTip = L.T("Mikrofon") + " · " + L.T("Sağ tık: aygıt seç");
            mic.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; inputs.Toggle(); };
        }
        Toggle("dark", "\uE708", L.T("Koyu mod"), () => SystemControls.DarkMode, () => SystemControls.DarkMode = !SystemControls.DarkMode);
        Toggle("awake", "\uE7E8", L.T("Uyanık tut"), () => assistant.KeepAwake, () => assistant.SetKeepAwake(!assistant.KeepAwake));
        Toggle("focus", "\uE7ED", L.T("Odak"), () => FocusMode.Active, FocusMode.Toggle,
            on => on ? "Açık" : L.F($"{FocusMode.Minutes} dk"));
        Toggle("widgets", "\uE7B3", L.T("Widget'lar"), () => !manager.Hidden, () => manager.SetHidden(!manager.Hidden), on => on ? "Görünür" : "Gizli");
        Radio("wifi", "\uE701", "Wi-Fi", () => SystemControls.RadioOnAsync(RadioKind.WiFi), _ => Task.CompletedTask, () => Open("ms-availablenetworks:"));
        Radio("bluetooth", "\uE702", "Bluetooth", () => SystemControls.RadioOnAsync(RadioKind.Bluetooth), on => SystemControls.SetRadioAsync(RadioKind.Bluetooth, on));
        Radio("airplane", "\uE709", "Uçak modu", SystemControls.AirplaneModeAsync, SystemControls.SetAirplaneModeAsync);
        Act("output", "\uE767", "Ses çıkışı", () => Open("ms-settings:sound"), SystemControls.OutputDeviceName());
        Act("saver", "\uEBB7", "Tasarruf", () => Open("ms-settings:batterysaver"), "Ayarlarda aç");
        Act("night", "\uE708", "Gece ışığı", () => Open("ms-settings:nightlight"), "Ayarlarda aç");
        // Canlı altyazı Windows 11 22H2 ile geldi; eskisinde düğme hiçbir şey yapmaz.
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
            Act("captions", "\uE7F0", "Canlı altyazı", SystemControls.ToggleLiveCaptions, "Win+Ctrl+L");
        Act("capture", "\uE722", "Görüntü al", () => _ = ScreenTools.CaptureAsync(), "Alan seç");
        Act("ocr", "\uE8D2", "Yazı oku", () => _ = ScreenTools.ReadTextAsync(), "Ekrandan");
        Act("color", "\uEF3C", "Renk seç", () => _ = ScreenTools.PickColorAsync(), "Kodu kopyala");
        Act("pin", "\uE718", "Sabitle", pinWindow, "Üstte tut");
        board.Show();
        panel.Children.Add(board.Grid);
        panel.Children.Add(board.Footer());

        panel.Children.Add(Label(L.T("Ses")));
        panel.Children.Add(VolumeRow(live, outputs.Toggle));
        panel.Children.Add(BrightnessRow());
        panel.Children.Add(outputs.View);
        panel.Children.Add(inputs.View);
        panel.Children.Insert(0, DeviceCards(manager, false, out _));
        if (BatteryRow(live) is { } battery)
        {
            battery.Margin = new Thickness(0, 0, 0, 6);
            panel.Children.Insert(0, battery);
        }

        panel.Children.Add(Label(L.T("Hızlı zamanlayıcı")));
        var timers = new UniformGrid { Columns = 4 };
        foreach (var minutes in new[] { 5, 10, 25, 45 })
        {
            var button = new Button
            {
                Style = (Style)Application.Current.FindResource("TileButton"),
                Content = L.F($"{minutes} dk"),
                Height = 32,
                Margin = new Thickness(2),
            };
            button.Click += (_, _) =>
            {
                close();
                assistant.AddReminder(DateTime.Now.AddMinutes(minutes), LiveTimers.QuickText(minutes));
                LiveTimers.SetQuick(minutes, TimeSpan.FromMinutes(minutes));
                ToastWindow.Show(L.T("Zamanlayıcı kuruldu"), L.F($"{minutes} dakika sonra haber vereceğim."));
            };
            timers.Children.Add(button);
        }
        panel.Children.Add(timers);

        var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        tick.Tick += (_, _) => live.ForEach(refresh => refresh());
        panel.Loaded += (_, _) => tick.Start();
        panel.Unloaded += (_, _) => tick.Stop();
        return panel;
    }

    /// <summary>Hoparlör düğmesi (sustur), kaydırıcı ve yüzde. Ses dışarıdan değişirse kaydırıcı da oynar.</summary>
    private static FrameworkElement VolumeRow(List<Action> live, Action? chooseDevice = null)
    {
        var slider = Slider(0);
        var percent = new TextBlock { Width = 36, TextAlignment = TextAlignment.Right, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        var icon = IconButton("\uE767", L.T("Sustur / aç"));
        if (chooseDevice != null)
        {
            icon.ToolTip = L.T("Sustur / aç") + " · " + L.T("Sağ tık: aygıt seç");
            icon.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; chooseDevice(); };
        }
        bool syncing = false;

        void Sync()
        {
            if (VolumeService.Get("") is not { } state) return;
            syncing = true;
            slider.Value = state.Level * 100;
            syncing = false;
            percent.Text = state.Muted ? L.T("Sessiz") : $"%{Math.Round(state.Level * 100)}";
            icon.Content = state.Muted || state.Level <= 0.001 ? "" : "";
            slider.Opacity = state.Muted ? 0.45 : 1;
        }
        slider.ValueChanged += (_, e) =>
        {
            if (syncing) return;
            if (VolumeService.Get("") is { Muted: true }) VolumeService.ToggleMute("");
            VolumeService.SetLevel("", e.NewValue / 100);
            Sync();
        };
        icon.Click += (_, _) =>
        {
            VolumeService.ToggleMute("");
            Sync();
        };
        // Tekerlekle de ayarlanır.
        slider.MouseWheel += (_, e) => slider.Value = Math.Clamp(slider.Value + Math.Sign(e.Delta) * 4, 0, 100);
        Sync();
        live.Add(Sync);
        return Row(icon, slider, percent);
    }

    /// <summary>Parlaklık satırı; ekran desteklemiyorsa (çoğu harici monitör) hiç görünmez.</summary>
    private static FrameworkElement BrightnessRow()
    {
        var slider = Slider(50);
        var percent = new TextBlock { Width = 36, TextAlignment = TextAlignment.Right, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        var row = Row(Glyph(""), slider, percent);
        row.Visibility = Visibility.Collapsed;

        // WMI yavaş: oku ve yaz arka planda; sürüklerken her adımı değil son değeri uygula.
        var apply = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        apply.Tick += (_, _) =>
        {
            apply.Stop();
            int value = (int)slider.Value;
            Task.Run(() => SystemControls.SetBrightness(value));
        };

        _ = LoadAsync();
        async Task LoadAsync()
        {
            if (await Task.Run(SystemControls.GetBrightness) is not { } current) return;
            slider.Value = current;
            percent.Text = $"%{current}";
            slider.ValueChanged += (_, e) =>
            {
                percent.Text = $"%{Math.Round(e.NewValue)}";
                apply.Stop();
                apply.Start();
            };
            row.Visibility = Visibility.Visible;
        }
        return row;
    }

    /// <summary>Üst çubuktaki ses düğmesinin paneli: ana ses, her uygulamanın sesi ve çıkış aygıtı.</summary>
    internal static FrameworkElement Mixer()
    {
        var live = new List<Action>();
        var panel = new StackPanel { Width = 312, Margin = new Thickness(4) };
        panel.Children.Add(Label(L.T("Ana ses")));
        var outputs = new DevicePicker(input: false);
        panel.Children.Add(VolumeRow(live, outputs.Toggle));
        panel.Children.Add(Label(L.T("Uygulamalar")));

        var apps = new StackPanel();
        panel.Children.Add(new ScrollViewer { Content = apps, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var rows = new Dictionary<string, Action<VolumeService.App>>(StringComparer.OrdinalIgnoreCase);
        void Sync()
        {
            var now = VolumeService.Apps();
            // Satırlar yalnızca uygulama listesi değişince yeniden kurulur; sürgü elinin altından kaçmasın.
            if (now.Count != rows.Count || now.Any(a => !rows.ContainsKey(a.Key)))
            {
                rows.Clear();
                apps.Children.Clear();
                foreach (var app in now) apps.Children.Add(AppRow(app, rows));
            }
            foreach (var app in now) rows[app.Key](app);
        }
        Sync();
        live.Add(Sync);

        panel.Children.Add(outputs.View);
        var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        tick.Tick += (_, _) => live.ForEach(refresh => refresh());
        panel.Loaded += (_, _) => tick.Start();
        panel.Unloaded += (_, _) => tick.Stop();
        return panel;
    }

    private static Grid AppRow(VolumeService.App app, Dictionary<string, Action<VolumeService.App>> rows)
    {
        var slider = Slider(0);
        var percent = new TextBlock { Width = 36, TextAlignment = TextAlignment.Right, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        var mute = IconButton("", app.Name + "  ·  " + L.T("Sustur / aç"));
        if (app.Path is { } path && ShellIcon.Get(path) is { } source)
            mute.Content = new Image { Source = ShellIcon.Fit(source, 20), Width = 20, Height = 20 };
        else mute.Content = "\uE767";
        bool syncing = false, muted = false;

        void Show(VolumeService.App state)
        {
            muted = state.Muted;
            syncing = true;
            if (!slider.IsMouseCaptureWithin) slider.Value = state.Level * 100;
            syncing = false;
            percent.Text = muted ? L.T("Sessiz") : $"%{Math.Round(state.Level * 100)}";
            slider.Opacity = mute.Opacity = muted ? 0.45 : 1;
        }
        slider.ValueChanged += (_, e) =>
        {
            if (syncing) return;
            VolumeService.SetApp(app.Key, e.NewValue / 100, muted: false);
            Show(app with { Level = (float)(e.NewValue / 100), Muted = false });
        };
        slider.MouseWheel += (_, e) =>
        {
            e.Handled = true;
            slider.Value = Math.Clamp(slider.Value + Math.Sign(e.Delta) * 4, 0, 100);
        };
        mute.Click += (_, _) =>
        {
            VolumeService.SetApp(app.Key, muted: !muted);
            Show(app with { Level = (float)(slider.Value / 100), Muted = !muted });
        };
        rows[app.Key] = Show;

        var middle = new StackPanel();
        middle.Children.Add(new TextBlock { Text = app.Name, FontSize = 11.5, Opacity = .75, Margin = new Thickness(4, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        middle.Children.Add(slider);
        return Row(mute, middle, percent);
    }

    /// <summary>
    /// Ses çıkışı ya da mikrofon için açılır liste. İkinci bir açılır pencere yerine yerinde genişler;
    /// aygıt çıkarıldıysa liste yeniden okunur.
    /// </summary>
    private sealed class DevicePicker
    {
        private readonly bool _input;
        private readonly StackPanel _list = new() { Visibility = Visibility.Collapsed };
        private readonly TextBlock _name = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _header;

        public DevicePicker(bool input)
        {
            _input = input;
            var mark = Glyph(input ? "\uE720" : "\uE7F5");
            mark.Width = 26;
            var arrow = Glyph("\uE70D");
            arrow.FontSize = 10;
            System.Windows.Controls.DockPanel.SetDock(arrow, System.Windows.Controls.Dock.Right);
            var line = new DockPanel { Width = 280, Children = { mark, arrow, _name } };
            _header = Line(line, L.T(input ? "Mikrofon seç" : "Ses çıkışı seç"));
            _header.Click += (_, _) => Toggle();
            View = new StackPanel { Margin = new Thickness(0, 2, 0, 0), Children = { _header, _list } };
            // Mikrofon listesi yalnızca istenince görünür; tek çıkış varsa seçecek bir şey yoktur.
            var devices = Fill();
            View.Visibility = !input && devices > 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        public FrameworkElement View { get; }

        public void Toggle()
        {
            bool open = _list.Visibility != Visibility.Visible;
            if (open && Fill() == 0) return;
            View.Visibility = Visibility.Visible;
            _list.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        }

        private static Button Line(UIElement content, string tip) => new()
        {
            Style = (Style)Application.Current.FindResource("TileButton"), Content = content, Height = 30,
            Margin = new Thickness(2, 1, 2, 1), Padding = new Thickness(4, 0, 8, 0), ToolTip = tip,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Focusable = true,
        };

        private int Fill()
        {
            var devices = AudioOutputs.List(_input);
            _name.Text = devices.FirstOrDefault(d => d.Current)?.Name ?? L.T("Aygıt yok");
            _list.Children.Clear();
            foreach (var device in devices)
            {
                var mark = Glyph(device.Current ? "\uE73E" : "");
                mark.Width = 26;
                mark.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                var text = new TextBlock
                {
                    Text = device.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = device.Current ? FontWeights.SemiBold : FontWeights.Normal,
                };
                var button = Line(new DockPanel { Width = 280, Children = { mark, text } }, device.Name);
                button.Click += (_, _) =>
                {
                    if (!device.Current) AudioOutputs.SetDefault(device.Id);
                    Fill();
                    _list.Visibility = Visibility.Collapsed;
                };
                _list.Children.Add(button);
            }
            return devices.Count;
        }
    }

    private static Grid Row(FrameworkElement left, FrameworkElement middle, FrameworkElement right)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(middle, 1);
        Grid.SetColumn(right, 2);
        row.Children.Add(left);
        row.Children.Add(middle);
        row.Children.Add(right);
        return row;
    }

    private static TextBlock Glyph(string glyph) => new()
    {
        Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = 16,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85,
    };

    private static Button IconButton(string glyph, string tip) => new()
    {
        Content = glyph, ToolTip = tip, Width = 30, Height = 30, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Left,
        Style = (Style)Application.Current.FindResource("IconButton"),
    };

    // Açık kutu: tonlu zemin, vurgu renkli simge ve çerçeve. Yüksek karşıtlıkta sistemin seçim renkleri.
    private static void Paint(Button tile, bool on)
    {
        if (tile.Tag is bool current && current == on) return;
        tile.Tag = on;
        var icon = (TextBlock)((StackPanel)tile.Content).Children[0];
        var status = (TextBlock)((StackPanel)tile.Content).Children[2];
        status.Opacity = on ? 1 : 0.7;
        if (on && SystemParameters.HighContrast)
        {
            tile.Background = SystemColors.HighlightBrush;
            tile.Foreground = SystemColors.HighlightTextBrush;
        }
        else if (on)
        {
            tile.SetResourceReference(Control.BackgroundProperty, "AccentSoft");
            tile.SetResourceReference(Control.BorderBrushProperty, "Accent");
            // Açık temada açık renkli vurgu soluk kalır; simge yazı rengini alır, çerçeve vurguyu taşır.
            icon.SetResourceReference(TextBlock.ForegroundProperty, ThemeService.Light ? "TextPrimary" : "Accent");
        }
        else
        {
            tile.SetResourceReference(Control.BackgroundProperty, "SubtleFill");
            tile.SetResourceReference(Control.BorderBrushProperty, "CardBorder");
            tile.ClearValue(Control.ForegroundProperty);
            icon.ClearValue(TextBlock.ForegroundProperty);
        }
    }

    private static void SetStatus(Button tile, string? text)
    {
        var status = (TextBlock)((StackPanel)tile.Content).Children[2];
        status.Text = text is null ? "" : L.T(text);
        status.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private static Button Tile(string icon, string text)
    {
        var content = new StackPanel { Width = 74 };
        content.Children.Add(new TextBlock
        {
            Text = icon,
            FontFamily = (FontFamily)Application.Current.FindResource("IconFont"),
            FontSize = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        content.Children.Add(new TextBlock
        {
            Text = L.T(text),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 5, 0, 1),
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        content.Children.Add(new TextBlock
        {
            FontSize = 10,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        return new Button
        {
            Style = (Style)Application.Current.FindResource("ControlTile"),
            Content = content,
            ToolTip = L.T(text),
            Height = 68,
            Margin = new Thickness(3),
            Padding = new Thickness(2),
        };
    }

    private static TextBlock Label(string text) => new() { Text = L.T(text), FontSize = 11, Opacity = 0.65, Margin = new Thickness(4, 10, 0, 2) };

    private static Slider Slider(double value) => new()
    {
        Style = (Style)Application.Current.FindResource("FlatSlider"),
        Value = value,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static void Open(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Error("Ayar sayfası açılamadı", ex);
        }
    }
}

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Tools;
using DeskWidgets.Widgets.NowPlaying;
using Windows.Devices.Radios;

namespace DeskWidgets.Core;

/// <summary>Üst çubuktan ve üst panelden açılan hızlı ayarlar paneli.</summary>
public static class ControlCenter
{
    private const string OffFill = "#1FFFFFFF";

    /// <param name="close">Paneli kapatır (ekran araçları gibi işlemlerden önce).</param>
    /// <param name="pinWindow">Son kullanılan pencereyi üstte sabitler.</param>
    public static FrameworkElement Build(WidgetManager manager, AssistantService assistant, Action close, Action pinWindow)
    {
        var panel = new StackPanel { Width = 312 };
        var tiles = new UniformGrid { Columns = 3 };
        // Dışarıdan değişebilen durumlar (mikrofon, ses…) panel açıkken saniyede bir yenilenir.
        var live = new List<Action>();

        // Aç/kapa karosu: açıkken vurgu rengi, altında "Açık / Kapalı" yazar.
        Button Toggle(string icon, string text, Func<bool> isOn, Action toggle, Func<bool, string>? status = null)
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
            tiles.Children.Add(tile);
            return tile;
        }

        // Tek seferlik işlem karosu: tıklayınca panel kapanır ve işlem yapılır.
        void Act(string icon, string text, Action action, string? status = null)
        {
            var tile = Tile(icon, text);
            Paint(tile, false);
            SetStatus(tile, status);
            tile.Click += (_, _) =>
            {
                close();
                action();
            };
            tiles.Children.Add(tile);
        }

        // Telsiz karosu: durumu Windows'tan okur; telsiz ya da erişim yoksa karo hiç görünmez.
        void Radio(string icon, string text, Func<Task<bool?>> read, Func<bool, Task> write, Action? openSettings = null)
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
                    tile.Visibility = Visibility.Collapsed;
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
            tiles.Children.Add(tile);
            _ = Load();
        }

        if (SystemControls.MicrophoneMuted() is not null)
            Toggle("", L.T("Mikrofon"), () => SystemControls.MicrophoneMuted() == false, SystemControls.ToggleMicrophone);
        Toggle("", L.T("Koyu mod"), () => SystemControls.DarkMode, () => SystemControls.DarkMode = !SystemControls.DarkMode);
        Toggle("", L.T("Uyanık tut"), () => assistant.KeepAwake, () => assistant.SetKeepAwake(!assistant.KeepAwake));
        Toggle("", L.T("Widget'lar"), () => !manager.Hidden, () => manager.SetHidden(!manager.Hidden), on => on ? "Görünür" : "Gizli");
        Radio("", "Wi-Fi", () => SystemControls.RadioOnAsync(RadioKind.WiFi), _ => Task.CompletedTask, () => Open("ms-availablenetworks:"));
        Radio("", "Bluetooth", () => SystemControls.RadioOnAsync(RadioKind.Bluetooth), on => SystemControls.SetRadioAsync(RadioKind.Bluetooth, on));
        Radio("", "Uçak modu", SystemControls.AirplaneModeAsync, SystemControls.SetAirplaneModeAsync);
        Act("", "Ses çıkışı", () => Open("ms-settings:sound"), SystemControls.OutputDeviceName());
        Act("", "Enerji tasarrufu", () => Open("ms-settings:batterysaver"), "Ayarlarda aç");
        // Canlı altyazı Windows 11 22H2 ile geldi; eskisinde düğme hiçbir şey yapmaz.
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
            Act("", "Canlı altyazı", SystemControls.ToggleLiveCaptions, "Win+Ctrl+L");
        Act("", "Ekran görüntüsü", () => _ = ScreenTools.CaptureAsync(), "Alan seç");
        Act("", "Yazı kopyala", () => _ = ScreenTools.ReadTextAsync(), "Ekrandan oku");
        Act("", "Renk seç", () => _ = ScreenTools.PickColorAsync(), "Kodu kopyala");
        Act("", "Pencereyi sabitle", pinWindow, "Üstte tut");
        panel.Children.Add(tiles);

        panel.Children.Add(Label(L.T("Ses")));
        panel.Children.Add(VolumeRow(live));
        panel.Children.Add(BrightnessRow());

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
                assistant.AddReminder(DateTime.Now.AddMinutes(minutes), $"{minutes} dakika doldu");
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
    private static FrameworkElement VolumeRow(List<Action> live)
    {
        var slider = Slider(0);
        var percent = new TextBlock { Width = 36, TextAlignment = TextAlignment.Right, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
        var icon = IconButton("", L.T("Sustur / aç"));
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

    private static void Paint(Button tile, bool on)
    {
        if (on)
        {
            tile.SetResourceReference(Control.BackgroundProperty, "Accent");
            tile.SetResourceReference(Control.ForegroundProperty, "OnAccent");
        }
        else
        {
            tile.Background = ThemeService.Tone(OffFill);
            tile.ClearValue(Control.ForegroundProperty);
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
        var content = new StackPanel { Width = 84 };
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
            Margin = new Thickness(0, 4, 0, 0),
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        content.Children.Add(new TextBlock
        {
            FontSize = 10,
            Opacity = 0.7,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        return new Button
        {
            Style = (Style)Application.Current.FindResource("TileButton"),
            Content = content,
            ToolTip = text,
            Height = 66,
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

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Tools;
using Forms = System.Windows.Forms;

namespace DeskWidgets.Core;

public static partial class ControlCenter
{
    /// <summary>Üst çubuktaki pile sol tıklayınca açılan panel.</summary>
    internal static StackPanel BatteryOverview(WidgetManager manager, List<Action> updates, Action openPower)
    {
        var panel = new StackPanel();
        var refresh = IconButton("\uE72C", L.T("Yeniden tara"));
        var header = new DockPanel { Margin = new Thickness(5, 0, 0, 8) };
        DockPanel.SetDock(refresh, System.Windows.Controls.Dock.Right);
        header.Children.Add(refresh);
        header.Children.Add(new TextBlock
        {
            Text = L.T("Cihazlar ve pil"), FontSize = 16, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });
        panel.Children.Add(header);
        if (BatteryRow(updates) is { } laptop)
        {
            var power = CardButton(laptop, L.T("Güç ayarları"));
            power.Click += (_, _) => openPower();
            panel.Children.Add(power);
        }
        var devices = DeviceCards(manager, true, out var reload);
        refresh.Click += async (_, _) =>
        {
            refresh.IsEnabled = false;
            await reload();
            refresh.IsEnabled = true;
        };
        panel.Children.Add(devices);
        return panel;
    }

    private static Button CardButton(FrameworkElement card, string? tip = null) => new()
    {
        Style = (Style)Application.Current.FindResource("BarButton"), Content = card, ToolTip = tip,
        HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0),
        Margin = new Thickness(0, 0, 0, 6), Focusable = true,
    };

    private static RingGauge Ring(int percent, bool low)
    {
        var ring = new RingGauge { Width = 38, Height = 38, Thickness = 3 };
        ring.SetResourceReference(RingGauge.TrackProperty, "SubtleFill");
        if (low) ring.Stroke = Brushes.OrangeRed;
        else ring.SetResourceReference(RingGauge.StrokeProperty, "Accent");
        ring.Set(percent);
        return ring;
    }

    private static Border Card(UIElement badge, UIElement value, UIElement content)
    {
        var box = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 10, 12, 10),
            Child = new DockPanel { Children = { badge, value, content } },
        };
        box.SetResourceReference(Border.BackgroundProperty, "SubtleFill");
        return box;
    }

    private static Grid Badge(RingGauge ring, string glyph)
    {
        var icon = Glyph(glyph.Length == 0 ? "\uE83F" : glyph);
        return new Grid { Children = { ring, icon }, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top };
    }

    private static TextBlock Percent(string text)
    {
        var value = new TextBlock
        {
            Text = text, FontSize = 17, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
        };
        DockPanel.SetDock(value, System.Windows.Controls.Dock.Right);
        return value;
    }

    private static TextBlock Note(string text) =>
        new() { Text = text, FontSize = 11, Opacity = .72, TextWrapping = TextWrapping.Wrap };

    /// <summary>Dizüstü pili; pili olmayan bilgisayarda null.</summary>
    private static FrameworkElement? BatteryRow(List<Action> live)
    {
        if (Forms.SystemInformation.PowerStatus.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery)) return null;
        var ring = Ring(0, false);
        var value = Percent("");
        var state = Note("");
        var content = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { new TextBlock { Text = L.T("Dizüstü pili"), FontSize = 13, FontWeight = FontWeights.SemiBold }, state },
        };
        void Sync()
        {
            var power = Forms.SystemInformation.PowerStatus;
            int percent = (int)Math.Round(Math.Clamp(power.BatteryLifePercent * 100, 0, 100));
            bool plugged = power.PowerLineStatus == Forms.PowerLineStatus.Online;
            ring.Set(percent);
            value.Text = $"%{percent}";
            state.Text = TopBarWindow.BatteryEstimate(plugged, power.BatteryLifeRemaining);
        }
        Sync();
        live.Add(Sync);
        return Card(Badge(ring, "\uE7F8"), value, content);
    }

    private static string DeviceGlyph(DeviceBattery.Device device)
    {
        string name = device.Name.ToLowerInvariant();
        bool Has(params string[] words) => words.Any(name.Contains);
        return device.Stage != null || Has("dualsense", "controller") ? "\uE7FC"
            : Has("keyboard", "tkl") ? "\uE765"
            : Has("mouse", "viper", "superlight") ? "\uE962"
            : Has("headset", "blackshark", "arctis", "buds", "airpods") ? "\uE7F6" : "";
    }

    /// <summary>
    /// Bağlı aygıtların kartları. Ayrıntılı görünümde tek sütun; denetim merkezinde tek aygıt tam genişlik,
    /// birden çoğu iki sütun. Karta basınca son okumalar açılır.
    /// </summary>
    private static Panel DeviceCards(WidgetManager manager, bool detailed, out Func<Task> reload)
    {
        var cards = new System.Windows.Controls.Primitives.UniformGrid { Columns = 1 };
        var open = new HashSet<string>();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        List<DeviceBattery.Device>? displayed = null;
        async Task Fill(bool force)
        {
            timer.Stop();
            var settings = manager.Settings;
            var devices = await PeripheralPower.Read(force);
            if (settings.EarbudScan) devices.AddRange(await PeripheralPower.Earbuds(force));
            if (!cards.IsLoaded) return;
            timer.Start();
            if (!force && displayed != null && displayed.SequenceEqual(devices)) return;
            displayed = devices;
            cards.Children.Clear();
            var shown = devices.Where(d => !settings.HiddenPeripherals.Contains(d.Key)).ToList();
            cards.Columns = detailed || shown.Count < 2 ? 1 : 2;
            foreach (var device in shown)
            {
                bool compact = cards.Columns > 1;
                var ring = Ring(device.Percent, !device.Charging && device.Percent <= settings.PeripheralLow.GetValueOrDefault(device.Key, 15));
                var card = BatteryCard(device, settings, ring, DeviceGlyph(device));
                var row = (DockPanel)card.Child;
                var content = (StackPanel)row.Children[2];
                if (compact)
                {
                    var value = (TextBlock)row.Children[1];
                    row.Children.Remove(value);
                    value.Margin = new Thickness(0);
                    content.Children.Insert(1, value);
                }
                var history = History(device);
                history.Visibility = open.Contains(device.Key) ? Visibility.Visible : Visibility.Collapsed;
                content.Children.Add(history);
                var button = CardButton(card, PeripheralPower.Details(device));
                button.Margin = compact ? new Thickness(2, 0, 2, 4) : new Thickness(0, 0, 0, 6);
                button.VerticalContentAlignment = VerticalAlignment.Stretch;
                button.Click += (_, _) =>
                {
                    if (!open.Remove(device.Key)) open.Add(device.Key);
                    history.Visibility = open.Contains(device.Key) ? Visibility.Visible : Visibility.Collapsed;
                };
                cards.Children.Add(button);
            }
            if (detailed && cards.Children.Count == 0)
                cards.Children.Add(new TextBlock { Text = L.T("Pil bilgisi bulunamadı."), Margin = new Thickness(8), Opacity = .75 });
        }
        async Task Safe(bool force)
        {
            try { await Fill(force); }
            catch (Exception ex) { Logger.Error("Pil paneli", ex); }
        }
        timer.Tick += (_, _) => _ = Safe(false);
        cards.Loaded += (_, _) => _ = Safe(false);
        cards.Unloaded += (_, _) => timer.Stop();
        reload = () => Safe(true);
        return cards;
    }

    /// <summary>Son okumalar ve yeterli örnek varsa tahmini süre; bilinmeyen değer uydurulmaz.</summary>
    private static StackPanel History(DeviceBattery.Device device)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var samples = PeripheralPower.Samples(device.Key);
        foreach (var (time, level) in samples.TakeLast(5))
            panel.Children.Add(Note($"{time.ToLocalTime():t}   %{level}"));
        int seconds = samples.Length > 1 && !device.Charging
            ? PeripheralPower.Estimate(samples[0].Level, device.Percent, samples[^1].Time - samples[0].Time) : 0;
        panel.Children.Add(Note(seconds > 0 ? L.T("Tahmini süre") + " ≈ " + ScreenTime.Format(seconds)
            : L.T("Tahmin için henüz yeterli okuma yok.")));
        panel.Children.Add(Note(device.Source));
        return panel;
    }

    private static Border BatteryCard(DeviceBattery.Device device, AppSettings settings, RingGauge ring, string glyph)
    {
        var badge = Badge(ring, glyph);
        var value = Percent(device.Label.Replace("◷ ", ""));
        var name = new TextBlock
        {
            Text = settings.PeripheralNames.GetValueOrDefault(device.Key, device.Name),
            FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap,
        };
        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        if (device.LastSeen is DateTime seen)
        {
            // Uyuyan aygıt: ay simgesi ve son okuma zamanı.
            ((TextBlock)badge.Children[1]).Text = "\uE708";
            badge.Opacity = .65;
            content.Children.Add(Note(L.T("Uyuyor") + " · " + L.T("Son okuma") + " " + seen.ToShortTimeString()));
        }
        else if (device.Charging) content.Children.Add(Note(L.T("Şarj oluyor")));
        return Card(badge, value, content);
    }
}

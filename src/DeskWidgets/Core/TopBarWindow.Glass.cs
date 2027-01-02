using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Windows.Networking.Connectivity;
using DeskWidgets.Widgets.NowPlaying;

namespace DeskWidgets.Core;

public sealed partial class TopBarWindow
{
    private static readonly string[] LeftKeys = ["title","tools","panel","command","download","control"];
    private static readonly string[] RightKeys = ["reminder","weather","load","screen","claude","codex","network","volume","battery","clock"];
    internal static IEnumerable<string[]> Groups(AppSettings settings)
    {
        var known = LeftKeys.Concat(RightKeys).Append("media").ToArray();
        var order = (settings.BarOrder ?? []).Intersect(known).ToArray();
        if (order.Length == known.Length)
        {
            int center = Array.IndexOf(order,"media");
            yield return order[..center];
            yield return ["media"];
            yield return order[(center+1)..];
            yield break;
        }
        foreach (var group in new[] { LeftKeys, new[]{"media"}, RightKeys })
            yield return (settings.BarOrder ?? []).Intersect(group).Concat(group).Distinct().ToArray();
    }

    private readonly Image _cover = new() { Width=22, Height=22, Margin=new Thickness(2,0,1,0),
        Clip=new RectangleGeometry(new Rect(0,0,22,22),5,5), Stretch=Stretch.UniformToFill };
    private readonly TextBlock _network = Glyph("\uE701");
    private readonly TextBlock _ram = new() { Width=61, VerticalAlignment=VerticalAlignment.Center, Opacity=.85 };
    internal void SetLoad(double cpu, double ram)
    {
        _load.Text = L.Language == "en" ? $"CPU {cpu:F0}%" : $"CPU %{cpu:F0}";
        _ram.Text = L.Language == "en" ? $"RAM {ram:F0}%" : $"RAM %{ram:F0}";
    }
    private readonly RingGauge _claudeRing = NewRing("#FF886A");
    private readonly RingGauge _codexRing = NewRing("#29CECE");
    private readonly Border _rightShell;
    private MediaSnapshot? _snapshot;
    private Popup? _player;
    private Action? _refreshPlayer;
    private long _nextNetwork;

    private void ArrangeItems()
    {
        if (_layoutLeft == null || _layoutRight == null || _overflow == null) return;
        var groups = Groups(_manager.Settings).ToArray();
        foreach (var (panel, keys) in new (Panel, string[])[] { (_layoutLeft, groups[0]), (_layoutRight, groups[2]) })
        {
            foreach (var key in keys)
                if (_items[key].Parent is Panel parent) parent.Children.Remove(_items[key]);
            foreach (var key in keys) panel.Children.Add(_items[key]);
        }
        _layoutRight.Children.Remove(_overflow);
        _layoutRight.Children.Add(_overflow);
        _title.Margin = new Thickness(0,0,6,0);
        _load.TextTrimming = _battery.TextTrimming = _screen.TextTrimming = TextTrimming.CharacterEllipsis;
        _screen.Width = 86;
        _battery.Width = 76;
        _volume.Width = 60;
        _weather.Width = 76;
        _title.MaxWidth = 170;
        // Referanstaki gibi grupları ince, uçları sönen çizgiler ayırır.
        foreach (var key in new[] { "tools", "claude", "network" })
            if (_items.TryGetValue(key, out var item) && item is Border group)
            {
                group.BorderThickness = new Thickness(1, 0, 0, 0);
                group.Padding = new Thickness(5,0,0,0);
                group.SetResourceReference(Border.BorderBrushProperty, "GlassDivider");
            }
    }

    private void UpdateNetwork()
    {
        if (Environment.TickCount64 < _nextNetwork || _manager.Settings.HiddenBarItems.Contains("network")) return;
        _nextNetwork = Environment.TickCount64 + 10000;
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            _network.Text = profile is null ? "\uE774" : profile.IsWlanConnectionProfile ? "\uE701" : "\uE839";
            _network.ToolTip = profile?.ProfileName ?? L.T("Ağ bağlantıları");
        }
        catch (Exception) { _network.Text = "\uE774"; }
    }

    private static RingGauge NewRing(string color, double size = 15, double thickness = 2) => new()
    {
        Width = size, Height = size, Thickness = thickness, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0),
        Stroke = ThemeService.Brush(color), Track = ThemeService.Tone("#4CFFFFFF"),
    };

    private static FrameworkElement Meter(TextBlock text, RingGauge ring)
    {
        var row = new StackPanel { Orientation=Orientation.Horizontal };
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(ring);
        row.Children.Add(text);
        return row;
    }

    private void ClosePlayer()
    {
        if (_player != null) _player.IsOpen = false;
    }

    private void UpdatePlayer() => _refreshPlayer?.Invoke();

}

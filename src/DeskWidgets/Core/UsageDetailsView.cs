using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeskWidgets.Tools;

namespace DeskWidgets.Core;

internal sealed class UsageDetailsView : StackPanel
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private readonly LimitRow _session = new("5 saatlik kullanım");
    private readonly LimitRow _week = new("Haftalık kullanım");
    private readonly TextBlock _status = Text("", 12);
    private readonly TextBlock _connection = Text("", 13);
    private readonly TextBlock _updated = Text("", 11);
    private readonly Button _refresh;

    public UsageDetailsView(string name, Action refresh)
    {
        Width = 320;
        Margin = new Thickness(10);
        var title = Text(name + " kullanımı", 17);
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new Thickness(0, 0, 0, 12);
        Children.Add(title);
        _connection.FontWeight = FontWeights.SemiBold;
        _connection.Margin = new Thickness(0, 0, 0, 12);
        Children.Add(_connection);
        Children.Add(_session);
        Children.Add(_week);
        _status.Margin = new Thickness(0, 4, 0, 6);
        _status.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        _updated.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        Children.Add(_status);
        Children.Add(_updated);
        var automatic = Text(name == "Codex" ? "Otomatik güncelleme: yaklaşık 2 dakikada bir · arka planda CLI sorgusu." :
            "Otomatik güncelleme: yaklaşık 3 dakikada bir · model isteği gönderilmez.", 11);
        automatic.Margin = new Thickness(0, 6, 0, 0);
        automatic.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        Children.Add(automatic);
        _refresh = new Button
        {
            Content = "Şimdi yenile", Margin = new Thickness(0, 10, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Style = (Style)Application.Current.FindResource("PanelButton")
        };
        _refresh.Click += (_, _) => refresh();
        Children.Add(_refresh);
    }

    public void Update(RateLimitSnapshot? snapshot, string? problem, DateTime now, bool refreshing,
        DateTime? retryAt = null, UsageProviderStatus? provider = null)
    {
        _session.Update(snapshot?.Session, now);
        _week.Update(snapshot?.Week, now);
        _refresh.IsEnabled = !refreshing && retryAt is null;
        _status.Text = refreshing ? "Güncelleniyor…" :
            problem is null ? "Yüzdeler kullanılan kotayı gösterir." :
            (snapshot is null ? "" : "Son bilinen değerler gösteriliyor. ") + problem;
        _connection.Text = provider?.Label ?? (refreshing ? "Güncelleniyor…" : problem is null && snapshot is not null ? "Kullanım bilgisi alındı" : "Bağlantı durumu");
        if (provider is not null) _status.Text = provider.Detail;
        if (!refreshing && retryAt is { } retry)
            _status.Text += $" Yeniden deneme {retry:HH:mm}.";
        _updated.Text = snapshot is null ? "Henüz güncel veri alınamadı." :
            "Son başarılı güncelleme " + snapshot.Updated.ToString("d MMMM HH:mm", Tr);
    }

    internal static string Countdown(DateTime resets, DateTime now)
    {
        var left = resets - now;
        if (left <= TimeSpan.Zero) return "Yeni dönem bilgisi bekleniyor.";
        if (left.TotalDays >= 1) return $"{(int)left.TotalDays} gün {left.Hours} saat kaldı";
        if (left.TotalHours >= 1) return $"{(int)left.TotalHours} saat {left.Minutes} dk kaldı";
        return $"{Math.Max(0, left.Minutes)} dk {left.Seconds} sn kaldı";
    }

    private static TextBlock Text(string text, double size)
    {
        var label = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
        return label;
    }

    private sealed class LimitRow : StackPanel
    {
        private readonly TextBlock _percent = Text("", 15);
        private readonly TextBlock _reset = Text("", 12);
        private readonly TextBlock _remaining = Text("", 12);
        private readonly ProgressBar _bar = new() { Maximum = 100, Height = 4, Margin = new Thickness(0, 6, 0, 7) };

        public LimitRow(string title)
        {
            Margin = new Thickness(0, 0, 0, 16);
            var row = new DockPanel();
            _percent.FontWeight = FontWeights.SemiBold;
            _percent.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            DockPanel.SetDock(_percent, Dock.Right);
            row.Children.Add(_percent);
            row.Children.Add(Text(title, 13));
            Children.Add(row);
            _bar.Style = (Style)Application.Current.FindResource("SlimProgress");
            Children.Add(_bar);
            Children.Add(_reset);
            _remaining.Margin = new Thickness(0, 3, 0, 0);
            _remaining.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            Children.Add(_remaining);
        }

        public void Update(LimitWindow? window, DateTime now)
        {
            bool current = window is not null && window.Resets > now;
            _percent.Text = current ? $"%{window!.Percent:0}" : "—";
            _bar.Value = current ? Math.Clamp(window!.Percent, 0, 100) : 0;
            _reset.Text = current
                ? "Yenilenir · " + window!.Resets.ToString("d MMMM dddd HH:mm", Tr)
                : window is null ? "Bu dönem için güncel veri yok." : "Dönem sona erdi.";
            _remaining.Text = current ? Countdown(window!.Resets, now) : "";
        }
    }
}

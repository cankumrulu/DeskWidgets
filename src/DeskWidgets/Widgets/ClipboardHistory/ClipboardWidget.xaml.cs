using System.Windows;
using System.Windows.Controls;
using DeskWidgets.Core;
using DeskWidgets.Tools;

namespace DeskWidgets.Widgets.ClipboardHistory;

/// <summary>Masaüstü görünümü de panelle aynı gizlilik, sınır ve sabitleme kaynağını kullanır.</summary>
public partial class ClipboardWidget : WidgetBase
{
    private ClipboardHistoryService? _history;
    private bool _started;
    public ClipboardWidget()
    {
        InitializeComponent();
        ClearButton.ToolTip = L.T("Sabitlenmemiş geçmişi temizle");
        ClearButton.Click += (_, _) => _history?.Clear();
    }
    internal void UseHistory(ClipboardHistoryService? history) => _history = history;
    public override void OnStart()
    {
        if (_started) return; _started = true;
        if (_history is not null) _history.Changed += Render;
        Render();
    }
    public override void OnStop()
    {
        if (_history is not null) _history.Changed -= Render;
        _started = false;
    }
    private void Render()
    {
        ItemsPanel.Children.Clear();
        foreach (var item in _history?.Items.Where(item => item.Kind is ClipKind.Text or ClipKind.Link).Take(8) ?? Enumerable.Empty<ClipItem>())
        {
            string preview = string.Join(" ", item.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var button = new Button { Style = (Style)FindResource("RowButton"), ToolTip = item.Pinned ? L.T("Sabit kayıt · tekrar kopyala") : L.T("Tekrar kopyala"),
                Margin = new Thickness(0, 2, 0, 2) };
            // Tür simgesi (bağlantı ya da yazı) ve tek satır önizleme.
            var glyph = new TextBlock { Text = item.Kind == ClipKind.Link ? "\uE71B" : "\uE8D2", FontSize = 13, Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center };
            glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
            glyph.SetResourceReference(TextBlock.ForegroundProperty, item.Pinned ? "Accent" : "TextSecondary");
            var row = new DockPanel();
            row.Children.Add(glyph);
            row.Children.Add(new TextBlock { Text = (item.Pinned ? "★ " : "") + (preview.Length > 120 ? preview[..120] : preview),
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            button.Content = row;
            button.Click += (_, _) => ClipPaster.SetClipboard(item); ItemsPanel.Children.Add(button);
        }
        Hint.Text = _history?.Status ?? L.T("Pano geçmişi bu görünüm için hazır değil.");
        Hint.Visibility = ItemsPanel.Children.Count == 0 || _history?.Problem is not null || _history?.Enabled == false ? Visibility.Visible : Visibility.Collapsed;
    }
}

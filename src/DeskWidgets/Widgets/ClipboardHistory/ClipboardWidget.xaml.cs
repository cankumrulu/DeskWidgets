using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.ClipboardHistory;

/// <summary>Son kopyalanan metinler. Yalnızca bellekte tutulur.</summary>
public partial class ClipboardWidget : WidgetBase
{
    private const int MaxItems = 8;
    private const int MaxLength = 20_000;
    private const int WmClipboardUpdate = 0x031D;

    private readonly List<string> _items = new();
    private HwndSource? _listener;

    public ClipboardWidget()
    {
        InitializeComponent();
        ClearButton.Click += (_, _) =>
        {
            _items.Clear();
            Render();
        };
    }

    public override void OnStart()
    {
        // Yalnızca pano bildirimi alan görünmez pencere.
        _listener = new HwndSource(new HwndSourceParameters("DeskWidgets.Clipboard") { ParentWindow = new IntPtr(-3) });
        _listener.AddHook(Hook);
        if (!AddClipboardFormatListener(_listener.Handle)) Logger.Error("Pano dinlenemiyor");
    }

    public override void OnStop()
    {
        if (_listener is null) return;
        RemoveClipboardFormatListener(_listener.Handle);
        _listener.Dispose();
        _listener = null;
    }

    private IntPtr Hook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmClipboardUpdate) Dispatcher.InvokeAsync(ReadClipboardAsync);
        return IntPtr.Zero;
    }

    private async Task ReadClipboardAsync()
    {
        // Kopyalayan uygulama panoyu kısa süre kilitli tutabiliyor; birkaç kez dene.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                var data = Clipboard.GetDataObject();
                if (data is null || IsPrivate(data) || data.GetData(DataFormats.UnicodeText) is not string text) return;
                if (string.IsNullOrWhiteSpace(text) || text.Length > MaxLength) return;

                _items.Remove(text);
                _items.Insert(0, text);
                if (_items.Count > MaxItems) _items.RemoveAt(MaxItems);
                Render();
                return;
            }
            catch (ExternalException)
            {
                await Task.Delay(60);
            }
        }
    }

    /// <summary>Parola yöneticileri "geçmişe alma" işareti koyar; bunlara uyulur.</summary>
    private static bool IsPrivate(IDataObject data)
    {
        if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")) return true;
        if (data.GetDataPresent("Clipboard Viewer Ignore")) return true;
        return data.GetData("CanIncludeInClipboardHistory") is MemoryStream flag && flag.Length >= 4 &&
               new BinaryReader(flag).ReadInt32() == 0;
    }

    private void Render()
    {
        ItemsPanel.Children.Clear();
        foreach (var text in _items)
        {
            var preview = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var button = new Button
            {
                Style = (Style)FindResource("RowButton"),
                Content = new TextBlock
                {
                    Text = preview.Length > 120 ? preview[..120] : preview,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
                ToolTip = "Tekrar kopyala",
            };
            button.Click += (_, _) =>
            {
                try
                {
                    Clipboard.SetDataObject(text, true);
                }
                catch (ExternalException ex)
                {
                    Logger.Error("Panoya yazılamadı", ex);
                }
            };
            ItemsPanel.Children.Add(button);
        }
        Hint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    [DllImport("user32.dll")]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
}

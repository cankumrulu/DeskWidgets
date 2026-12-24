using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeskWidgets.Core;

namespace DeskWidgets.Tools;

/// <summary>Ctrl+Alt+V: <see cref="ClipboardView"/>'ı küçük bir pencerede açar, seçileni önceki pencereye yapıştırır.</summary>
public sealed class ClipboardPicker : Window
{
    private static ClipboardPicker? _open;

    private readonly IntPtr _target;
    private readonly ClipboardView _view;
    private bool _closing;

    public static void Toggle(ClipboardHistoryService history)
    {
        if (_open is not null)
        {
            _open.Dismiss();
            return;
        }
        _open = new ClipboardPicker(history, GetForegroundWindow());
        _open.Show();
        _open.Activate();
        _open._view.FocusSearch();
    }

    public ClipboardPicker(ClipboardHistoryService history, IntPtr target)
    {
        _target = target;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - Math.Min(620, Math.Max(300, area.Width - 24))) / 2;
        Top = area.Top + area.Height * 0.16;

        _view = new ClipboardView(history, item => _ = PasteAsync(item), Dismiss);
        Content = new Border { Style = (Style)Application.Current.FindResource("WidgetCard"), Child = _view };

        Deactivated += (_, _) => Dismiss();
        Closed += (_, _) =>
        {
            if (_open == this) _open = null;
        };
    }

    private async Task PasteAsync(ClipItem item)
    {
        if (!ClipPaster.SetClipboard(item)) return;
        Dismiss();
        await ClipPaster.PasteIntoAsync(_target);
    }

    private void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        Close();
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
}

/// <summary>Seçilen pano kaydını panoya koyar ve istenirse önceki pencereye yapıştırır.</summary>
public static class ClipPaster
{
    public static bool SetClipboard(ClipItem item)
    {
        try
        {
            if (item.Kind == ClipKind.Image) Clipboard.SetImage(item.Image!);
            else Clipboard.SetDataObject(item.Text, true);
            return true;
        }
        catch (ExternalException ex)
        {
            Logger.Error("Panoya yazılamadı", ex);
            return false;
        }
    }

    /// <summary>Hedef pencereyi öne alır ve Ctrl+V gönderir; hedef gerçekten öne gelmediyse yapıştırmaz.</summary>
    public static async Task PasteIntoAsync(IntPtr target)
    {
        if (target == IntPtr.Zero || !SetForegroundWindow(target)) return;
        await Task.Delay(120);
        if (GetForegroundWindow() != target) return;
        const byte control = 0x11, v = 0x56;
        const uint keyUp = 0x2;
        keybd_event(control, 0, 0, UIntPtr.Zero);
        keybd_event(v, 0, 0, UIntPtr.Zero);
        keybd_event(v, 0, keyUp, UIntPtr.Zero);
        keybd_event(control, 0, keyUp, UIntPtr.Zero);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
}

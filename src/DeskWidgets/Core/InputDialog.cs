using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace DeskWidgets.Core;

/// <summary>Koyu pencere başlığı: Windows vurgu rengiyle boyanmak yerine panel zeminiyle aynı renk.</summary>
public static class DarkChrome
{
    public const string Background = "#FF17171C";

    public static void Apply(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        int dark = ThemeService.Light ? 0 : 1, color = ThemeService.Light ? 0x00F6F4F4 : 0x001C1717; // COLORREF: 0x00BBGGRR. Renk nitelikleri Windows 10'da yok sayılır.
        DwmSetWindowAttribute(handle, 20 /* koyu başlık */, ref dark, sizeof(int));
        DwmSetWindowAttribute(handle, 35 /* başlık rengi */, ref color, sizeof(int));
        DwmSetWindowAttribute(handle, 34 /* kenarlık rengi */, ref color, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

/// <summary>Tek satırlık metin girişi için küçük diyalog.</summary>
public static class InputDialog
{
    public static string? Show(Window? owner, string title, string prompt, string initialValue)
    {
        var box = new TextBox
        {
            Style = (Style)Application.Current.FindResource("CardTextBox"),
            Text = initialValue,
            Margin = new Thickness(0, 10, 0, 16),
        };
        var window = Dialogs.Create(owner, title, prompt, box, "Tamam", "İptal", defaultIsCancel: false);
        window.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return window.ShowDialog() == true ? box.Text : null;
    }
}

/// <summary>Panelle aynı görünümde onay ve bilgi pencereleri (sistemin açık renkli ileti kutusu yerine).</summary>
public static class Dialogs
{
    /// <summary>Evet/vazgeç sorusu. Geri alınamaz işlerde Enter "vazgeç"e basar.</summary>
    public static bool Confirm(Window? owner, string title, string message, string yes = "Evet", string no = "Vazgeç", bool dangerous = false) =>
        Create(owner, title, message, null, yes, no, defaultIsCancel: dangerous).ShowDialog() == true;

    public static void Info(Window? owner, string title, string message) =>
        Create(owner, title, message, null, "Tamam", null, defaultIsCancel: false).ShowDialog();

    public static Window Create(Window? owner, string title, string message, UIElement? extra, string yes, string? no, bool defaultIsCancel)
    {
        var panel = new StackPanel { Margin = new Thickness(20, 16, 20, 18), Width = 340 };
        panel.Children.Add(new TextBlock { Text = message, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        if (extra is not null) panel.Children.Add(extra);

        var window = new Window
        {
            Title = title,
            Content = panel,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Topmost = true,
            Owner = owner,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            Background = ThemeService.Tone(DarkChrome.Background),
            Foreground = ThemeService.Ink,
        };
        window.SetResourceReference(Control.FontFamilyProperty, "UiFont");
        window.SourceInitialized += (_, _) => DarkChrome.Apply(window);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, extra is null ? 18 : 0, 0, 0) };
        Button Make(string text, bool accent)
        {
            var button = new Button
            {
                Content = L.T(text),
                Style = (Style)Application.Current.FindResource("PanelButton"),
                MinWidth = 92, Margin = new Thickness(8, 0, 0, 0),
                Tag = accent ? "selected" : null, // Vurgu renkli çerçeve: Enter'ın bastığı düğme.
            };
            buttons.Children.Add(button);
            return button;
        }
        var ok = Make(yes, !defaultIsCancel);
        ok.IsDefault = !defaultIsCancel;
        // Show() ile açılan pencerede DialogResult atanamaz; orada düğme yalnızca kapatır.
        ok.Click += (_, _) => { try { window.DialogResult = true; } catch (InvalidOperationException) { window.Close(); } };
        if (no is not null)
        {
            var cancel = Make(no, defaultIsCancel);
            cancel.IsCancel = true;
            cancel.IsDefault = defaultIsCancel;
        }
        else
        {
            window.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) window.Close(); };
        }
        panel.Children.Add(buttons);
        return window;
    }
}

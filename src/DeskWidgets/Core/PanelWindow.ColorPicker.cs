using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DeskWidgets.Core;

public sealed partial class PanelWindow
{
    private enum ColorTarget { Accent, Card, Bar }

    private Action? _closeColorEditor;

    private void AddCustomColor(WrapPanel row, string? selectedHex, string startHex,
        ThemeColor[] presets, ColorTarget target, Action<string> apply)
    {
        var host = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var label = new StackPanel { Orientation = Orientation.Horizontal };
        if (selectedHex is not null) label.Children.Add(Swatch(selectedHex));
        label.Children.Add(Text(L.T("Özel…"), 12));

        var toggle = Button(label, null, selectedHex is not null);
        void CloseEditor()
        {
            host.Content = null;
            toggle.Tag = selectedHex is null ? null : "selected";
            _closeColorEditor = null;
        }

        toggle.Click += (_, _) =>
        {
            bool wasOpen = host.Content is not null;
            _closeColorEditor?.Invoke();
            if (wasOpen) return;

            var editor = BuildColorEditor(ThemeService.Brush(startHex).Color, presets, target,
                cancel: () => { CloseEditor(); toggle.Focus(); },
                apply: hex => { CloseEditor(); apply(hex); });
            editor.Loaded += (_, _) => editor.BringIntoView();
            host.Content = editor;
            toggle.Tag = "selected";
            _closeColorEditor = CloseEditor;
        };

        row.Children.Add(toggle);
        _body.Children.Add(row);
        _body.Children.Add(host);
    }

    private Border BuildColorEditor(Color initial, ThemeColor[] presets, ColorTarget target,
        Action cancel, Action<string> apply)
    {
        var (hue, saturation, value) = ToHsv(initial);
        bool allowOpacity = target != ColorTarget.Accent;
        var draft = allowOpacity ? initial : Color.FromRgb(initial.R, initial.G, initial.B);
        bool updating = false;
        var panel = new StackPanel();
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panel.Children.Add(columns);

        var gradient = new Grid { Height = 126, Cursor = Cursors.Cross };
        gradient.Children.Add(new Border
        {
            Background = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0)
        });
        gradient.Children.Add(new Border
        {
            Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90)
        });
        var marker = new Ellipse { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, Fill = Brushes.Black };
        var markerLayer = new Canvas { IsHitTestVisible = false };
        markerLayer.Children.Add(marker);
        gradient.Children.Add(markerLayer);
        var hueStops = new GradientStopCollection();
        for (int i = 0; i <= 6; i++)
            hueStops.Add(new GradientStop(FromHsv(i * 60, 1, 1, 255), i / 6.0));
        var hueSlider = new Slider
        {
            Style = (Style)FindResource("ColorPickerSlider"),
            Minimum = 0, Maximum = 360, Value = hue, SmallChange = 1, LargeChange = 15,
            IsMoveToPointEnabled = true, Background = new LinearGradientBrush(hueStops, 0),
            Margin = new Thickness(0, 8, 0, 0)
        };
        System.Windows.Automation.AutomationProperties.SetName(hueSlider, "Renk tonu");
        var colorField = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        colorField.Children.Add(new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = gradient });
        colorField.Children.Add(hueSlider);
        columns.Children.Add(colorField);

        var options = new StackPanel();
        Grid.SetColumn(options, 1);
        columns.Children.Add(options);
        var swatches = new WrapPanel();
        var presetButtons = new List<(Button Button, Color Color)>();
        options.Children.Add(swatches);

        var hex = new TextBox
        {
            Foreground = ThemeService.Ink, Background = ThemeService.Tone("#202027"), CaretBrush = ThemeService.Ink,
            BorderBrush = ThemeService.Tone("#484851"), Padding = new Thickness(8, 4, 8, 4),
            VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 7
        };
        System.Windows.Automation.AutomationProperties.SetName(hex, "HEX");
        var hexRow = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
        var hexLabel = Text(L.T("HEX"), 12);
        hexLabel.Margin = new Thickness(0, 0, 10, 0);
        hexLabel.VerticalAlignment = VerticalAlignment.Center;
        hexRow.Children.Add(hexLabel);
        hexRow.Children.Add(hex);
        options.Children.Add(hexRow);
        var error = Text("#RRGGBB biçiminde bir renk gir.", 11);
        error.Foreground = ThemeService.Brush("#FF8888");
        options.Children.Add(error);

        var opacity = new Slider { Minimum = 0, Maximum = 100, Value = draft.A * 100.0 / 255,
            SmallChange = 1, LargeChange = 10, IsMoveToPointEnabled = true,
            Style = (Style)FindResource("ColorPickerSlider") };
        var opacityLabel = Text("", 12);
        if (allowOpacity)
        {
            opacityLabel.Margin = new Thickness(0, 8, 0, 3);
            options.Children.Add(opacityLabel);
            options.Children.Add(opacity);
            System.Windows.Automation.AutomationProperties.SetName(opacity, "Opaklık");
        }

        var previewText = Text(target switch
        {
            ColorTarget.Accent => "●  Vurgu rengi",
            ColorTarget.Card => "Widget kartı",
            _ => "DeskWidgets   ·   Claude   ·   Codex"
        }, 13);
        var preview = new Border { Padding = new Thickness(12, 8, 12, 8), CornerRadius = new CornerRadius(7), Child = previewText };
        var backdrop = new Border
        {
            Padding = new Thickness(6), CornerRadius = new CornerRadius(10), Child = preview,
            Background = new LinearGradientBrush(Color.FromRgb(70, 57, 86), Color.FromRgb(31, 65, 75), 0)
        };
        var previewLabel = Text(L.T("Canlı önizleme"), 12, faded: true);
        previewLabel.Margin = new Thickness(0, 11, 0, 5);
        panel.Children.Add(previewLabel);
        panel.Children.Add(backdrop);

        var confirm = Button(L.T("Uygula"), () => apply(allowOpacity ? draft.ToString() : RgbHex(draft)), selected: true);
        var actions = Wrap(Button(L.T("İptal"), cancel), confirm);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        actions.Margin = new Thickness(0, 10, 0, 0);
        panel.Children.Add(actions);

        foreach (var preset in presets)
        {
            var color = ThemeService.Brush(preset.Hex).Color;
            var swatch = Swatch(preset.Hex);
            swatch.Margin = new Thickness(0);
            var button = Button(swatch, () => SetColor(color));
            button.Padding = new Thickness(4);
            button.Margin = new Thickness(0, 0, 4, 5);
            button.ToolTip = preset.Name;
            System.Windows.Automation.AutomationProperties.SetName(button, preset.Name);
            swatches.Children.Add(button);
            presetButtons.Add((button, color));
        }

        void PlaceMarker()
        {
            Canvas.SetLeft(marker, gradient.ActualWidth * saturation - marker.Width / 2);
            Canvas.SetTop(marker, gradient.ActualHeight * (1 - value) - marker.Height / 2);
            marker.Fill = new SolidColorBrush(Color.FromRgb(draft.R, draft.G, draft.B));
        }

        void Render(bool updateHex = true)
        {
            updating = true;
            if (updateHex) hex.Text = RgbHex(draft);
            hueSlider.Value = hue;
            opacity.Value = draft.A * 100.0 / 255;
            updating = false;
            error.Visibility = Visibility.Collapsed;
            confirm.IsEnabled = true;
            gradient.Background = new SolidColorBrush(FromHsv(hue, 1, 1, 255));
            opacityLabel.Text = L.F($"Opaklık %{opacity.Value:0}");
            var solid = Color.FromRgb(draft.R, draft.G, draft.B);
            opacity.Background = new LinearGradientBrush(Color.FromArgb(0, draft.R, draft.G, draft.B), solid, 0);
            preview.Background = target == ColorTarget.Accent
                ? ThemeService.Brush(_manager.Settings.CardColor, ThemeService.Cards[0].Hex)
                : new SolidColorBrush(draft);
            previewText.Foreground = target == ColorTarget.Accent ? new SolidColorBrush(draft) : ThemeService.Ink;
            foreach (var entry in presetButtons)
                entry.Button.Tag = entry.Color == draft ? "selected" : null;
            PlaceMarker();
        }

        void SetColor(Color color, bool updateHex = true)
        {
            draft = allowOpacity ? color : Color.FromRgb(color.R, color.G, color.B);
            var hsv = ToHsv(draft);
            if (hsv.Saturation > 0) hue = hsv.Hue;
            saturation = hsv.Saturation;
            value = hsv.Value;
            Render(updateHex);
        }

        void SelectPoint(Point point)
        {
            saturation = Math.Clamp(point.X / gradient.ActualWidth, 0, 1);
            value = 1 - Math.Clamp(point.Y / gradient.ActualHeight, 0, 1);
            draft = FromHsv(hue, saturation, value, draft.A);
            Render();
        }

        gradient.SizeChanged += (_, _) => PlaceMarker();
        gradient.MouseLeftButtonDown += (_, e) =>
        {
            gradient.CaptureMouse();
            SelectPoint(e.GetPosition(gradient));
            e.Handled = true;
        };
        gradient.MouseMove += (_, e) =>
        {
            if (gradient.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
                SelectPoint(e.GetPosition(gradient));
        };
        gradient.MouseLeftButtonUp += (_, _) => gradient.ReleaseMouseCapture();
        hueSlider.ValueChanged += (_, _) =>
        {
            if (updating) return;
            hue = hueSlider.Value;
            draft = FromHsv(hue, saturation, value, draft.A);
            Render();
        };
        opacity.ValueChanged += (_, _) =>
        {
            if (updating) return;
            draft.A = (byte)Math.Round(opacity.Value * 255 / 100);
            Render();
        };
        hex.TextChanged += (_, _) =>
        {
            if (updating) return;
            var digits = hex.Text.StartsWith('#') ? hex.Text[1..] : hex.Text;
            if (digits.Length == 6 && uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
                SetColor(Color.FromArgb(draft.A, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb), updateHex: false);
            else
            {
                confirm.IsEnabled = false;
                error.Visibility = Visibility.Visible;
            }
        };
        panel.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            cancel();
        };

        Render();
        return new Border
        {
            Background = ThemeService.Tone("#222228"), BorderBrush = ThemeService.Tone("#404048"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12), Margin = new Thickness(0, 0, 8, 8), Child = panel
        };
    }

    private static string RgbHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static (double Hue, double Saturation, double Value) ToHsv(Color color)
    {
        var rgb = System.Drawing.Color.FromArgb(color.R, color.G, color.B);
        double max = Math.Max(color.R, Math.Max(color.G, color.B));
        double min = Math.Min(color.R, Math.Min(color.G, color.B));
        return (rgb.GetHue(), max == 0 ? 0 : (max - min) / max, max / 255);
    }

    private static Color FromHsv(double hue, double saturation, double value, byte alpha)
    {
        double sector = (hue % 360) / 60;
        double chroma = value * saturation;
        double intermediate = chroma * (1 - Math.Abs(sector % 2 - 1));
        var (r, g, b) = (int)sector switch
        {
            0 => (chroma, intermediate, 0d),
            1 => (intermediate, chroma, 0d),
            2 => (0d, chroma, intermediate),
            3 => (0d, intermediate, chroma),
            4 => (intermediate, 0d, chroma),
            _ => (chroma, 0d, intermediate)
        };
        double offset = value - chroma;
        return Color.FromArgb(alpha, (byte)Math.Round(255 * (r + offset)),
            (byte)Math.Round(255 * (g + offset)), (byte)Math.Round(255 * (b + offset)));
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace DeskWidgets.Core;

internal sealed class OnboardingTooltip : Window
{
    private readonly StackPanel _body = new();
    private readonly Grid _progress = new() { Height = 4, Margin = new Thickness(0, 9, 0, 17) };
    private readonly ScaleTransform _fill = new(0, 1);
    private readonly TextBlock _step = Label("", 12);
    private readonly Border _card;

    public OnboardingTooltip(Action previous, Action next, Action skip, Action close)
    {
        Title = L.T("DeskWidgets turu");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = true;
        Topmost = true;
        Background = Brushes.Transparent;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(FontFamilyProperty, "UiFont");
        SetResourceReference(ForegroundProperty, "TextPrimary");

        Previous = previous;
        Next = next;
        Skip = skip;
        CloseTour = close;
        var column = new StackPanel();
        var header = new DockPanel();
        var exit = ActionButton("×", close);
        exit.ToolTip = L.T("Turu kapat (Esc)");
        System.Windows.Automation.AutomationProperties.SetName(exit, "Turu kapat");
        DockPanel.SetDock(exit, Dock.Right);
        header.Children.Add(exit);
        _step.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(_step);
        column.Children.Add(header);

        var track = new Border { CornerRadius = new CornerRadius(2) };
        track.SetResourceReference(Border.BackgroundProperty, "SubtleFill");
        var fill = new Border { CornerRadius = new CornerRadius(2), RenderTransform = _fill };
        fill.SetResourceReference(Border.BackgroundProperty, "Accent");
        _progress.Children.Add(track);
        _progress.Children.Add(fill);
        column.Children.Add(_progress);
        column.Children.Add(_body);

        _card = new Border { Child = column, Padding = new Thickness(20, 14, 20, 18), Margin = new Thickness(13),
            CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 19, ShadowDepth = 3, Opacity = .33 } };
        _card.SetResourceReference(Border.BackgroundProperty, "PopupBackground");
        _card.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
        Content = new ScrollViewer { Content = _card, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
    }

    private Action Previous { get; }
    private Action Next { get; }
    private Action Skip { get; }
    private Action CloseTour { get; }

    public void Render(OnboardingState state, FrameworkElement? practice, params Button[] actions)
    {
        var step = state.Step;
        _step.Text = L.F($"DeskWidgets  /  {state.Index + 1:00} — {OnboardingStep.All.Count:00}");
        if (OnboardingAnimations.Enabled)
            _fill.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(_fill.ScaleX, state.Progress, OnboardingAnimations.Duration(280)) { EasingFunction = OnboardingAnimations.Ease() });
        else _fill.ScaleX = state.Progress;

        _body.Children.Clear();
        var hero = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var icon = MakeIcon(step);
        icon.Margin = new Thickness(0, 0, 10, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        hero.Children.Add(icon);
        var title = Label(step.Title, 22);
        title.FontWeight = FontWeights.SemiBold;
        hero.Children.Add(title);
        _body.Children.Add(hero);
        var description = Label(step.Description, 13);
        description.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
        description.Margin = new Thickness(0, 0, 0, 10);
        _body.Children.Add(description);
        if (step.Shortcut is { } id && Shortcuts.Text(id) is { Length: > 0 } keys) _body.Children.Add(Keycaps(keys));

        if (practice is not null) _body.Children.Add(practice);
        if (actions.Length > 0)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
            foreach (var action in actions) row.Children.Add(action);
            _body.Children.Add(row);
        }

        var footer = new WrapPanel { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        if (state.IsFirst) footer.Children.Add(ActionButton(L.T("Şimdilik atla"), CloseTour));
        else
        {
            footer.Children.Add(ActionButton(L.T("Geri"), Previous));
            if (!state.IsLast) footer.Children.Add(ActionButton(L.T("Adımı atla"), Skip));
        }
        footer.Children.Add(ActionButton(state.IsFirst ? L.T("Turu başlat") : state.IsLast ? L.T("DeskWidgets’i kullanmaya başla") : L.T("İleri"), Next, true));
        _body.Children.Add(footer);
        OnboardingAnimations.Enter(_body);
    }

    private static FrameworkElement MakeIcon(OnboardingStep step)
    {
        if (step.Stage == OnboardingStage.Welcome &&
            typeof(OnboardingTooltip).Assembly.GetManifestResourceStream("DeskWidgets.ico") is { } stream)
        {
            using (stream)
            {
                var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var logo = decoder.Frames.OrderBy(frame => Math.Abs(frame.PixelWidth - 48)).First();
                return new Image { Source = logo, Width = 26, Height = 26 };
            }
        }
        var glyph = Label(step.Icon, 23);
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        glyph.Foreground = ReadableAccent();
        return glyph;
    }

    /// <summary>Vurgu rengi koyu (açık temada açık) seçilmişse kartta okunacak kadar açılır ya da koyulaştırılır.</summary>
    internal static SolidColorBrush ReadableAccent()
    {
        var accent = Application.Current.TryFindResource("Accent") is SolidColorBrush brush ? brush.Color : Colors.Gray;
        var toward = ThemeService.Light ? Colors.Black : Colors.White;
        var back = ThemeService.Light ? Color.FromRgb(0xF2, 0xF2, 0xF5) : Color.FromRgb(0x24, 0x24, 0x2A);
        static double Luminance(Color c)
        {
            static double Part(byte v) => v <= 10 ? v / 3294.0 : Math.Pow((v / 255.0 + .055) / 1.055, 2.4);
            return .2126 * Part(c.R) + .7152 * Part(c.G) + .0722 * Part(c.B);
        }
        static double Contrast(Color a, Color b) =>
            (Math.Max(Luminance(a), Luminance(b)) + .05) / (Math.Min(Luminance(a), Luminance(b)) + .05);
        var color = accent;
        for (double mix = .1; mix <= 1 && Contrast(color, back) < 4.5; mix += .1)
            color = Color.FromRgb((byte)(accent.R + (toward.R - accent.R) * mix), (byte)(accent.G + (toward.G - accent.G) * mix),
                (byte)(accent.B + (toward.B - accent.B) * mix));
        return new SolidColorBrush(color);
    }

    internal static TextBlock Label(string text, double size) => new()
    {
        Text = L.T(text), FontSize = size, TextWrapping = TextWrapping.Wrap
    };

    internal static FrameworkElement Feature(string glyph, string title)
    {
        var row = new DockPanel();
        var icon = Label(glyph, 16);
        icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        icon.Foreground = ReadableAccent();
        icon.Margin = new Thickness(0, 0, 10, 0);
        row.Children.Add(icon);
        row.Children.Add(Label(title, 13));
        var tile = new Border { Child = row, Padding = new Thickness(10, 8, 10, 8),
            CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 3, 0, 3) };
        tile.SetResourceReference(Border.BackgroundProperty, "SubtleFill");
        return tile;
    }

    internal static Button ActionButton(string text, Action run, bool primary = false)
    {
        var button = new Button { Content = L.T(text), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 2, 4, 2),
            Style = (Style)Application.Current.FindResource("PanelButton"), Tag = primary ? "selected" : null };
        button.Click += (_, _) => run();
        return button;
    }

    internal static FrameworkElement Keycaps(string shortcut)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 5) };
        foreach (string key in shortcut.Split('+'))
        {
            var label = Label(key, 12);
            label.FontFamily = new FontFamily("Consolas");
            var cap = new Border { CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1, 1, 1, 3),
                Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 4, 0), Child = label };
            cap.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
            cap.SetResourceReference(Border.BackgroundProperty, "SubtleFill");
            row.Children.Add(cap);
        }
        return row;
    }
}

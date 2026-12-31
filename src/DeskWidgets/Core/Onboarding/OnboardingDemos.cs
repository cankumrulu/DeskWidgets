using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeskWidgets.Tools;

namespace DeskWidgets.Core;

internal static class OnboardingAnimations
{
    public static bool Enabled => SystemParameters.ClientAreaAnimation;
    public static Duration Duration(int milliseconds) => new(TimeSpan.FromMilliseconds(Enabled ? milliseconds : 0));
    public static CubicEase Ease() => new() { EasingMode = EasingMode.EaseOut };

    public static void Enter(FrameworkElement element, double offset = 10)
    {
        if (!Enabled) return;
        var scale = new ScaleTransform(.975, .975);
        var slide = new TranslateTransform(0, offset);
        var transforms = new TransformGroup();
        transforms.Children.Add(scale);
        transforms.Children.Add(slide);
        element.RenderTransform = transforms;
        element.RenderTransformOrigin = new Point(.5, .5);
        element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, Duration(240)) { FillBehavior = FillBehavior.Stop });
        foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
            scale.BeginAnimation(property, new DoubleAnimation(.975, 1, Duration(280)) { EasingFunction = Ease() });
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offset, 0, Duration(290)) { EasingFunction = Ease() });
    }
}

internal static class OnboardingDemos
{
    private const string SampleFormat = "DeskWidgets.Onboarding.SampleFile";

    public static FrameworkElement Clipboard(Action close)
    {
        var response = OnboardingTooltip.Label(L.T("Ara veya bir örneği sabitle."), 12);
        var history = new List<ClipItem>
        {
            new() { Kind = ClipKind.Text, Text = L.T("Toplantı notları") },
            new() { Kind = ClipKind.Link, Text = L.T("https://example.com/rehber") },
            new() { Kind = ClipKind.Text, Text = L.T("Alışveriş listesi") },
        };
        var view = new ClipboardView(history, _ =>
        {
            response.Text = L.T("✓ Örnek seçildi");
            OnboardingAnimations.Enter(response, 4);
        }, close);
        var panel = new StackPanel();
        panel.Children.Add(view);
        panel.Children.Add(response);
        return panel;
    }

    public static FrameworkElement Shelf()
    {
        var sample = OnboardingTooltip.ActionButton(L.T("▤  örnek-plan.txt"), () => { });
        var status = OnboardingTooltip.Label(L.T("Örnek dosyayı buraya bırak"), 13);
        var drop = Surface(status);
        drop.AllowDrop = true;
        drop.Padding = new Thickness(14, 18, 14, 18);
        void AddExample()
        {
            status.Text = L.T("✓ örnek-plan.txt rafa eklendi");
            OnboardingAnimations.Enter(status, 5);
        }
        sample.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                DragDrop.DoDragDrop(sample, new DataObject(SampleFormat, "example"), DragDropEffects.Copy);
        };
        drop.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(SampleFormat, false) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        drop.Drop += (_, e) =>
        {
            if (e.Data.GetDataPresent(SampleFormat, false)) AddExample();
            e.Handled = true;
        };
        var area = new StackPanel();
        area.Children.Add(sample);
        area.Children.Add(drop);
        area.Children.Add(OnboardingTooltip.ActionButton(L.T("Örneği rafa ekle"), AddExample));
        return area;
    }

    public static FrameworkElement Widget(Action success)
    {
        var canvas = new Canvas { Height = 74, ClipToBounds = true };
        canvas.SetResourceReference(Panel.BackgroundProperty, "SubtleFill");
        var sample = Surface(OnboardingTooltip.Label(L.T("◷  Örnek saat widget’ı"), 12));
        sample.Width = 150;
        sample.Cursor = Cursors.SizeAll;
        Canvas.SetLeft(sample, 8);
        Canvas.SetTop(sample, 8);
        canvas.Children.Add(sample);
        Point start = default;
        double left = 0;
        bool moved = false;
        sample.MouseLeftButtonDown += (_, e) =>
        {
            start = e.GetPosition(canvas);
            left = Canvas.GetLeft(sample);
            moved = false;
            sample.CaptureMouse();
        };
        sample.MouseMove += (_, e) =>
        {
            if (!sample.IsMouseCaptured) return;
            double delta = e.GetPosition(canvas).X - start.X;
            moved |= Math.Abs(delta) > 6;
            Canvas.SetLeft(sample, Math.Clamp(left + delta, 0, Math.Max(0, canvas.ActualWidth - sample.Width)));
        };
        sample.MouseLeftButtonUp += (_, _) =>
        {
            sample.ReleaseMouseCapture();
            if (moved) success();
        };
        return canvas;
    }

    private static Border Surface(FrameworkElement content)
    {
        var card = new Border { Child = content, Padding = new Thickness(10), CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BackgroundProperty, "PopupBackground");
        card.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
        return card;
    }
}

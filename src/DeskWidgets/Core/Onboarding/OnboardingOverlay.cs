using System.Windows;
using System.Windows.Controls;
using GuideLine.Core;
using GuideLine.Core.Elements;
using GuideLine.WPF.View;

namespace DeskWidgets.Core;

internal sealed class OnboardingOverlay : IDisposable
{
    private readonly Grid _host;
    private readonly GuideLine_View _view;
    private GuideLineManager? _manager;
    private FrameworkElement? _target;

    public OnboardingOverlay(Grid host, bool interactive)
    {
        _host = host;
        _view = new GuideLine_View
        {
            HighlightMargin = 5, HighlightCornerRadius = 10, ShowInfoPanel = false, OverlayOpacity = .42,
            IsHitTestVisible = interactive, AnimateDialog = OnboardingAnimations.Enabled,
            AnimationDuration = TimeSpan.FromMilliseconds(280)
        };
        _host.Children.Add(_view);
    }

    public void Guide(FrameworkElement target, OnboardingStep step)
    {
        if (_target == target || !target.IsVisible || PresentationSource.FromVisual(target) is null ||
            PresentationSource.FromVisual(target) != PresentationSource.FromVisual(_host)) return;
        Stop();
        _target = target;
        _manager = new GuideLineManager();
        _manager.AddGuideLine(new GuideLineItem(new[] { new GuideLineStep(step.Title, step.Description, target) }));
        _manager.StartGuideLine(_view);
        if (OnboardingAnimations.Enabled)
            _view.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(
                .65, 1, OnboardingAnimations.Duration(240)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
    }

    private void Stop()
    {
        _manager?.StopGuideLine();
        _manager = null;
        _target = null;
    }

    public void Dispose()
    {
        Stop();
        _host.Children.Remove(_view);
    }
}

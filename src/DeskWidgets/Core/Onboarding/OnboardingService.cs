namespace DeskWidgets.Core;

internal static class OnboardingService
{
    private static WidgetManager? _manager;
    private static CommandEngine? _commands;
    private static OnboardingController? _tour;

    public static void Configure(WidgetManager manager, CommandEngine commands)
    {
        _manager = manager;
        _commands = commands;
    }

    public static void Start()
    {
        if (_tour is not null)
        {
            _tour.Activate();
            return;
        }
        if (_manager is null || _commands is null) return;
        _tour = new OnboardingController(_manager, _commands, OnClosed);
        _tour.Show();
    }

    private static void OnClosed()
    {
        _tour = null;
        if (_manager is { } manager) OnboardingState.Acknowledge(manager.Settings, manager.Save);
    }

    public static bool TryShortcut(OnboardingStage stage) => _tour?.TryShortcut(stage) == true;

    public static bool TryClose()
    {
        if (_tour is null) return false;
        _tour.Close();
        return true;
    }

    public static void Shutdown()
    {
        _manager = null;
        _commands = null;
        _tour?.Close(immediate: true);
    }
}

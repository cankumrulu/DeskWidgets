namespace DeskWidgets.Core;

internal sealed class OnboardingState
{
    public int Index { get; private set; }
    public OnboardingStep Step => OnboardingStep.All[Index];
    public bool IsFirst => Index == 0;
    public bool IsLast => Index == OnboardingStep.All.Count - 1;
    public double Progress => (Index + 1.0) / OnboardingStep.All.Count;

    public bool Move(int delta)
    {
        int next = Math.Clamp(Index + delta, 0, OnboardingStep.All.Count - 1);
        if (next == Index) return false;
        Index = next;
        return true;
    }

    public static bool ShouldAutoStart(AppSettings settings) => !settings.TourDone && (!settings.FirstRunDone || settings.TourPending);

    public static void Acknowledge(AppSettings settings, Action save)
    {
        if (settings.TourDone && !settings.TourPending) return;
        settings.TourDone = true;
        settings.TourPending = false;
        save();
    }
}

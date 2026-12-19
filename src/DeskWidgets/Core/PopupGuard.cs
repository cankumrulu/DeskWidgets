namespace DeskWidgets.Core;

/// <summary>
/// Üst panel pencere dışına tıklanınca kapanır; ama panelden açılan bir klasör seçme penceresi
/// panelin etkinliğini alır. Böyle işlemler <see cref="Hold"/> içinde yapılırsa panel kapanmaz.
/// </summary>
public static class PopupGuard
{
    public static bool Held { get; private set; }

    public static T Hold<T>(Func<T> action)
    {
        var before = Held;
        Held = true;
        try
        {
            return action();
        }
        finally
        {
            Held = before;
        }
    }
}

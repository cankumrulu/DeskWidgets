using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DeskWidgets.Core;
using DeskWidgets.Tools;

namespace DeskWidgets.Widgets.Robot;

/// <summary>Adı değiştirilebilen (varsayılan "Toparlak"), tıklanınca masaüstündeki dosyaları klasörlere toplayan temizlik robotu.</summary>
public partial class RobotWidget : WidgetBase
{
    private readonly DesktopTidier _tidier = new();
    private readonly VacuumArt _art = new();
    private CancellationTokenSource? _cancel;
    private readonly DispatcherTimer _hide = new();
    private Action? _yes, _no;
    private bool _busy;

    private const string DefaultName = "Toparlak";

    private string RobotName => GetSetting("name", DefaultName);
    private bool IncludeShortcuts => GetBool("shortcuts", false);

    public RobotWidget()
    {
        InitializeComponent();
        Parked.Content = _art;
        RobotButton.Click += (_, _) => Ask();
        YesButton.Click += (_, _) => _yes?.Invoke();
        NoButton.Click += (_, _) => _no?.Invoke();
        _hide.Tick += (_, _) => Quiet();
    }

    public override void OnStart() => NameText.Text = RobotName;

    public override void OnStop()
    {
        _cancel?.Cancel();
        _hide.Stop();
    }

    public override IEnumerable<MenuItem> GetMenuItems()
    {
        var rename = new MenuItem { Header = L.T("İsmini değiştir…") };
        rename.Click += (_, _) => Rename();
        yield return rename;

        var shortcuts = new MenuItem { Header = L.T("Kısayolları da topla"), IsCheckable = true, IsChecked = IncludeShortcuts };
        shortcuts.Click += (_, _) => SetBool("shortcuts", shortcuts.IsChecked);
        yield return shortcuts;

        var undo = new MenuItem { Header = L.T("Son toplamayı geri al") };
        undo.Click += (_, _) => Undo();
        yield return undo;
    }

    private void Rename()
    {
        var input = InputDialog.Show(Window.GetWindow(this), L.T("Temizlik Robotu"), L.T("Robotunun adı ne olsun?"), RobotName);
        if (input is null) return;
        var name = input.Trim();
        // Boş bırakılırsa varsayılan ada döner.
        SetSetting("name", name.Length == 0 ? DefaultName : name);
        NameText.Text = RobotName;
        Say($"Artık adım {RobotName}!", seconds: 4);
    }

    private void NamePlate_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return; // Tek tık sürüklemeye kalsın.
        e.Handled = true;
        Rename();
    }

    /// <summary>Kaç dosya olduğunu söyler ve toplamadan önce onay ister.</summary>
    public void Ask()
    {
        if (_busy) return;
        List<TidyItem> items;
        try
        {
            items = _tidier.Plan(IncludeShortcuts);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Error("Masaüstü okunamadı", ex);
            Say("Masaüstünü okuyamadım.", seconds: 6);
            return;
        }

        if (items.Count == 0)
        {
            Say("Masaüstün tertemiz! ✨", _tidier.CanUndo ? "Geri al" : null, Undo, seconds: 6);
            return;
        }

        var summary = string.Join(", ", items.GroupBy(i => i.Folder).OrderByDescending(g => g.Count())
            .Take(3).Select(g => $"{g.Key}: {g.Count()}"));
        Say($"{items.Count} dosya var ({summary}). Toplayayım mı?", "Topla", () => _ = CleanAsync(items), "Vazgeç", Quiet);
    }

    private async Task CleanAsync(List<TidyItem> items)
    {
        _busy = true;
        Quiet();
        _cancel = new CancellationTokenSource();

        // Robot istasyondan ayrılır: aynı yerde hareketli kopyası açılır.
        double dpi = PresentationSource.FromVisual(this)?.CompositionTarget.TransformToDevice.M11 ?? 1;
        var corner = _art.PointToScreen(new Point(0, 0));
        var far = _art.PointToScreen(new Point(_art.Width, 0));
        double scale = (far.X - corner.X) / dpi / _art.Width;
        Parked.Visibility = Visibility.Hidden;
        List<TidyMove> moves;
        try
        {
            moves = await new CleaningRun(_tidier).RunAsync(items, new Point(corner.X / dpi, corner.Y / dpi), scale, dpi, _cancel.Token);
        }
        finally
        {
            Parked.Visibility = Visibility.Visible;
            _busy = false;
        }

        int skipped = items.Count - moves.Count;
        var message = L.F($"{moves.Count} dosyayı toparladım!") + (skipped > 0 ? L.F($" {skipped} tanesi açık ya da kilitli, yerinde kaldı.") : "");
        Say(message, moves.Count > 0 ? "Geri al" : null, Undo, seconds: 12);
    }

    private void Undo()
    {
        if (_busy) return;
        try
        {
            int restored = _tidier.Undo();
            Say(restored > 0 ? $"{restored} dosyayı eski yerine koydum." : "Geri alınacak bir şey yok.", seconds: 6);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Logger.Error("Geri alınamadı", ex);
            Say("Geri alamadım.", seconds: 6);
        }
    }

    // ---- Balon ----

    private void Say(string message, string? yes = null, Action? onYes = null, string? no = null, Action? onNo = null, int seconds = 0)
    {
        Message.Text = message;
        _yes = onYes;
        _no = onNo;
        YesButton.Content = yes;
        NoButton.Content = no;
        YesButton.Visibility = yes is null ? Visibility.Collapsed : Visibility.Visible;
        NoButton.Visibility = no is null ? Visibility.Collapsed : Visibility.Visible;
        Buttons.Visibility = yes is null && no is null ? Visibility.Collapsed : Visibility.Visible;
        Bubble.Visibility = Visibility.Visible;

        _hide.Stop();
        if (seconds <= 0) return;
        _hide.Interval = TimeSpan.FromSeconds(seconds);
        _hide.Start();
    }

    private void Quiet()
    {
        _hide.Stop();
        Bubble.Visibility = Visibility.Hidden;
    }
}

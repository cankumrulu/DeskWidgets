using System.Globalization;
using System.Windows.Controls;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.Clock;

public partial class ClockWidget : WidgetBase
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private readonly DispatcherTimer _timer = new();

    public ClockWidget()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => Tick();
    }

    private bool ShowSeconds => GetBool("showSeconds", false);

    public override void OnStart() => Tick();

    public override void OnStop() => _timer.Stop();

    private void Tick()
    {
        var now = DateTime.Now;
        TimeText.Text = now.ToString(ShowSeconds ? "HH:mm:ss" : "HH:mm", Tr);
        DateText.Text = now.ToString("d MMMM yyyy, dddd", Tr); // 12 Aralık 2026, Cumartesi

        // Bir sonraki saniye başına hizala; kayma birikmesin.
        _timer.Stop();
        _timer.Interval = TimeSpan.FromMilliseconds(1000 - now.Millisecond + 5);
        _timer.Start();
    }

    public override IEnumerable<MenuItem> GetMenuItems()
    {
        var seconds = new MenuItem { Header = "Saniyeleri göster", IsCheckable = true, IsChecked = ShowSeconds };
        seconds.Click += (_, _) =>
        {
            SetBool("showSeconds", seconds.IsChecked);
            Tick();
        };
        yield return seconds;
    }
}

using System.Globalization;
using System.Windows.Controls;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.Clock;

public partial class ClockWidget : WidgetBase
{
    private static CultureInfo Tr => L.Culture;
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

        double passed = now.TimeOfDay.TotalHours / 24 * 100;
        DayBar.Value = passed;
        DayText.Text = L.F($"Günün %{(int)passed} kadarı geçti");
        WeekText.Text = L.F($"{ISOWeek.GetWeekOfYear(now)}. hafta");

        // Bir sonraki saniye (saniye gizliyse dakika) başına hizala; kayma birikmesin.
        _timer.Stop();
        _timer.Interval = TimeSpan.FromMilliseconds((ShowSeconds ? 1000 : 60000 - now.Second * 1000) - now.Millisecond + 5);
        _timer.Start();
    }

    public override IEnumerable<MenuItem> GetMenuItems()
    {
        var seconds = new MenuItem { Header = L.T("Saniyeleri göster"), IsCheckable = true, IsChecked = ShowSeconds };
        seconds.Click += (_, _) =>
        {
            SetBool("showSeconds", seconds.IsChecked);
            Tick();
        };
        yield return seconds;
    }
}

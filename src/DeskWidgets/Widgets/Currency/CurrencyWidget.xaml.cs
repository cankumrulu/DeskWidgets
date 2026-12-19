using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.Currency;

/// <summary>
/// Dolar, euro ve sterlinin TL karşılığı. Kaynak: frankfurter.dev (Avrupa Merkez Bankası
/// referans kurları, iş günlerinde bir kez yayımlanır; anlık piyasa kuru değildir).
/// </summary>
public partial class CurrencyWidget : WidgetBase
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly string[] Codes = { "USD", "EUR", "GBP" };

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromHours(1) };
    private readonly Dictionary<string, List<double>> _history = new();
    private DateOnly _date;

    public CurrencyWidget()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) => await RefreshAsync();
        AmountBox.TextChanged += (_, _) => Convert();
        CurrencyButton.Click += (_, _) =>
        {
            var next = Codes[(Array.IndexOf(Codes, Selected) + 1) % Codes.Length];
            SetSetting("currency", next);
            Convert();
        };
    }

    private string Selected => GetSetting("currency", "USD");

    public override async void OnStart()
    {
        _timer.Start();
        Convert();
        await RefreshAsync();
    }

    public override void OnStop() => _timer.Stop();

    private async Task RefreshAsync()
    {
        try
        {
            var from = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var url = $"https://api.frankfurter.dev/v1/{from}..?base=USD&symbols=TRY,EUR,GBP";
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));

            var history = Codes.ToDictionary(c => c, _ => new List<double>());
            var date = default(DateOnly);
            foreach (var day in doc.RootElement.GetProperty("rates").EnumerateObject().OrderBy(d => d.Name, StringComparer.Ordinal))
            {
                double lira = day.Value.GetProperty("TRY").GetDouble();
                history["USD"].Add(lira);
                history["EUR"].Add(lira / day.Value.GetProperty("EUR").GetDouble());
                history["GBP"].Add(lira / day.Value.GetProperty("GBP").GetDouble());
                date = DateOnly.ParseExact(day.Name, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            }

            foreach (var (code, values) in history) _history[code] = values;
            _date = date;
            Render();
        }
        catch (Exception ex)
        {
            Logger.Error("Döviz kuru alınamadı", ex);
            StatusText.Text = "Bağlantı kurulamadı, sonra tekrar denenecek.";
        }
    }

    private void Render()
    {
        RatesPanel.Children.Clear();
        foreach (var code in Codes)
        {
            if (!_history.TryGetValue(code, out var values) || values.Count == 0) continue;

            double last = values[^1];
            double change = values.Count > 1 ? (last / values[^2] - 1) * 100 : 0;

            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            foreach (var width in new[] { 44.0, 86.0, 70.0 })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            row.ColumnDefinitions.Add(new ColumnDefinition());

            Add(row, 0, new TextBlock { Text = code, FontSize = 13, Foreground = (Brush)FindResource("TextSecondary") });
            Add(row, 1, new TextBlock { Text = string.Format(Tr, "{0:0.00} ₺", last), FontSize = 15 });
            Add(row, 2, Sparkline(values));
            Add(row, 3, new TextBlock
            {
                Text = string.Format(Tr, "{0}{1:0.00}%", change >= 0 ? "▲ " : "▼ ", Math.Abs(change)),
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = change >= 0 ? (Brush)FindResource("Accent") : Brushes.OrangeRed,
                ToolTip = "Bir önceki iş gününe göre",
            });
            RatesPanel.Children.Add(row);
        }

        StatusText.Text = string.Format(Tr, "{0:d MMMM} referans kuru (günlük, anlık değil)", _date.ToDateTime(default));
        Convert();
    }

    private static void Add(Grid grid, int column, UIElement element)
    {
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    /// <summary>Son bir ayın küçük grafiği.</summary>
    private System.Windows.Shapes.Polyline Sparkline(List<double> values)
    {
        const double width = 62, height = 16;
        double min = values.Min(), range = Math.Max(values.Max() - min, 1e-9);
        var points = new PointCollection(values.Select((v, i) => new Point(
            values.Count == 1 ? width : width * i / (values.Count - 1),
            height - (v - min) / range * height)));
        return new System.Windows.Shapes.Polyline
        {
            Points = points,
            Stroke = (Brush)FindResource("TextSecondary"),
            StrokeThickness = 1.2,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Son 30 gün",
        };
    }

    private void Convert()
    {
        CurrencyButton.Content = Selected;
        var valid = double.TryParse(AmountBox.Text, NumberStyles.Number, Tr, out var amount);
        ResultText.Text = valid && _history.TryGetValue(Selected, out var values) && values.Count > 0
            ? string.Format(Tr, "= {0:N2} ₺", amount * values[^1])
            : "";
    }

    public override IEnumerable<MenuItem> GetMenuItems()
    {
        var refresh = new MenuItem { Header = "Şimdi yenile" };
        refresh.Click += async (_, _) => await RefreshAsync();
        yield return refresh;
    }
}

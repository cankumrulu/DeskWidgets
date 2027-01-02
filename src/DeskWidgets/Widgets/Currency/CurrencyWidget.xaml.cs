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
    private static CultureInfo Tr => L.Culture;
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
            StatusText.Text = L.T("Bağlantı kurulamadı, sonra tekrar denenecek.");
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

            // Simge rozeti · ad · son bir ayın grafiği · fiyat ve günlük değişim
            var row = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            foreach (var width in new[] { new GridLength(42), new GridLength(40), new GridLength(1, GridUnitType.Star), GridLength.Auto })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });

            var symbol = new TextBlock
            {
                Text = code == "USD" ? "$" : code == "EUR" ? "€" : "£", FontSize = 16, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            symbol.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            var badge = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), HorizontalAlignment = HorizontalAlignment.Left, Child = symbol };
            badge.SetResourceReference(Border.BackgroundProperty, "SubtleFill");
            Add(row, 0, badge);
            Add(row, 1, new TextBlock { Text = code, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            Add(row, 2, Sparkline(values));

            var price = new StackPanel { MinWidth = 78 };
            price.Children.Add(new TextBlock { Text = string.Format(Tr, "{0:0.00} ₺", last), FontSize = 16, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Right });
            var delta = new TextBlock
            {
                Text = string.Format(Tr, "{0}{1:0.00}%", change >= 0 ? "▲ " : "▼ ", Math.Abs(change)),
                FontSize = 11, TextAlignment = TextAlignment.Right, ToolTip = L.T("Bir önceki iş gününe göre"),
            };
            if (change >= 0) delta.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            else delta.Foreground = Brushes.OrangeRed;
            price.Children.Add(delta);
            Add(row, 3, price);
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
        const double width = 80, height = 22;
        double min = values.Min(), range = Math.Max(values.Max() - min, 1e-9);
        var points = new PointCollection(values.Select((v, i) => new Point(
            values.Count == 1 ? width : width * i / (values.Count - 1),
            height - (v - min) / range * height)));
        return new System.Windows.Shapes.Polyline
        {
            Points = points,
            Stroke = (Brush)FindResource("TextSecondary"),
            StrokeThickness = 1.5,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = L.T("Son 30 gün"),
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
        var refresh = new MenuItem { Header = L.T("Şimdi yenile") };
        refresh.Click += async (_, _) => await RefreshAsync();
        yield return refresh;
    }
}

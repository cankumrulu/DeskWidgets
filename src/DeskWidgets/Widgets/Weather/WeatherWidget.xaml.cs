using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DeskWidgets.Core;

namespace DeskWidgets.Widgets.Weather;

public partial class WeatherWidget : WidgetBase
{
    private static CultureInfo Tr => L.Culture;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(15) };
    private CancellationTokenSource? _cts;

    public WeatherWidget()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) => await RefreshAsync();
    }

    private string City => GetSetting("city", "İstanbul");

    public override void OnStart()
    {
        _timer.Start();
        _ = RefreshAsync();
    }

    public override void OnStop()
    {
        _timer.Stop();
        _cts?.Cancel();
    }

    private async Task RefreshAsync()
    {
        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;

        try
        {
            var location = await ResolveLocationAsync(ct);
            if (location is null)
            {
                ShowStatus($"\"{City}\" bulunamadı. Sağ tık → Şehri değiştir.");
                return;
            }

            var data = await WeatherService.GetForecastAsync(location.Latitude, location.Longitude, ct);
            Render(location.Name, data);
            StatusText.Visibility = Visibility.Collapsed;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Yeni bir yenileme başladı ya da widget kapandı.
        }
        catch (Exception ex)
        {
            Logger.Error("Hava durumu alınamadı", ex);
            // Son başarılı veri ekranda kalır; sadece uyarı gösterilir.
            ShowStatus("Bağlantı kurulamadı, birazdan tekrar denenecek.");
        }
    }

    /// <summary>Koordinatları önbellekten okur; şehir değiştiyse yeniden arar.</summary>
    private async Task<GeoLocation?> ResolveLocationAsync(CancellationToken ct)
    {
        if (GetSetting("geoCity", "") == City &&
            double.TryParse(GetSetting("lat", ""), NumberStyles.Float, Inv, out var lat) &&
            double.TryParse(GetSetting("lon", ""), NumberStyles.Float, Inv, out var lon))
        {
            return new GeoLocation(GetSetting("geoName", City), lat, lon);
        }

        var location = await WeatherService.FindCityAsync(City, ct);
        if (location is not null)
        {
            Config.Settings["lat"] = location.Latitude.ToString(Inv);
            Config.Settings["lon"] = location.Longitude.ToString(Inv);
            Config.Settings["geoName"] = location.Name;
            Config.Settings["geoCity"] = City;
            SaveSettings();
        }
        return location;
    }

    private void Render(string cityName, WeatherData data)
    {
        var (text, _) = WeatherCodes.Describe(data.WeatherCode, data.IsDay);
        CityText.Text = cityName;
        IconHost.Child = new WeatherArt(data.WeatherCode, data.IsDay, 112);
        TempText.Text = Degrees(data.Temperature);
        DescText.Text = text;
        DetailText.Text = L.F($"Hissedilen {Degrees(data.FeelsLike)} · Nem %{data.Humidity} · Rüzgâr {Math.Round(data.WindSpeed)} km/sa");

        ForecastGrid.Children.Clear();
        foreach (var (day, index) in data.Daily.Skip(1).Take(3).Select((d, i) => (d, i)))
        {
            var (description, _) = WeatherCodes.Describe(day.WeatherCode);
            var cell = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, ToolTip = description };
            var name = new TextBlock { Text = day.Date.ToString("ddd", Tr), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            cell.Children.Add(name);
            cell.Children.Add(new WeatherArt(day.WeatherCode, true, 30) { Margin = new Thickness(0, 4, 0, 4) });
            cell.Children.Add(new TextBlock
            {
                Text = L.F($"{Degrees(day.Max)} / {Degrees(day.Min)}"),
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            // Sütunlar ince dikey çizgiyle ayrılır.
            var column = new Border { Child = cell, BorderThickness = new Thickness(index == 0 ? 0 : 1, 0, 0, 0) };
            column.SetResourceReference(Border.BorderBrushProperty, "CardBorder");
            ForecastGrid.Children.Add(column);
        }
    }

    private void ShowStatus(string message)
    {
        StatusText.Text = message;
        StatusText.Visibility = Visibility.Visible;
    }

    // int'e çevirmek "-0°" görüntüsünü engeller.
    private static string Degrees(double value) =>
        $"{(int)Math.Round(value, MidpointRounding.AwayFromZero)}°";

    public override IEnumerable<MenuItem> GetMenuItems()
    {
        var changeCity = new MenuItem { Header = L.T("Şehri değiştir…") };
        changeCity.Click += (_, _) =>
        {
            var input = InputDialog.Show(Window.GetWindow(this), L.T("Hava Durumu"),
                L.T("Hangi şehrin hava durumu gösterilsin?"), City);
            if (string.IsNullOrWhiteSpace(input)) return;
            SetSetting("city", input.Trim());
            _ = RefreshAsync();
        };
        yield return changeCity;

        var refresh = new MenuItem { Header = L.T("Şimdi yenile") };
        refresh.Click += (_, _) => _ = RefreshAsync();
        yield return refresh;
    }
}

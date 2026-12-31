using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace DeskWidgets.Widgets.Weather;

public sealed record GeoLocation(string Name, double Latitude, double Longitude);

public sealed record DailyForecast(DateOnly Date, int WeatherCode, double Max, double Min);

public sealed record WeatherData(
    double Temperature,
    double FeelsLike,
    int Humidity,
    double WindSpeed,
    int WeatherCode,
    bool IsDay,
    IReadOnlyList<DailyForecast> Daily);

/// <summary>Open-Meteo istemcisi — ücretsiz, API anahtarı gerektirmez.</summary>
public static class WeatherService
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("DeskWidgets/0.1");
        return client;
    }

    public static async Task<GeoLocation?> FindCityAsync(string city, CancellationToken ct = default)
    {
        var url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(city)}&count=1&language=tr&format=json";
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url, ct));

        if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            return null;

        var r = results[0];
        return new GeoLocation(
            r.GetProperty("name").GetString() ?? city,
            r.GetProperty("latitude").GetDouble(),
            r.GetProperty("longitude").GetDouble());
    }

    public static async Task<WeatherData> GetForecastAsync(double latitude, double longitude, CancellationToken ct = default)
    {
        // Türkçe yerelde ondalık ayırıcı virgül olduğu için koordinatlar InvariantCulture ile yazılmalı.
        var url = string.Create(Inv,
            $"https://api.open-meteo.com/v1/forecast?latitude={latitude}&longitude={longitude}" +
            $"&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day" +
            $"&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=4");

        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url, ct));
        var root = doc.RootElement;
        var current = root.GetProperty("current");
        var daily = root.GetProperty("daily");

        var times = daily.GetProperty("time");
        var codes = daily.GetProperty("weather_code");
        var maxes = daily.GetProperty("temperature_2m_max");
        var mins = daily.GetProperty("temperature_2m_min");

        var days = new List<DailyForecast>();
        for (int i = 0; i < times.GetArrayLength(); i++)
        {
            days.Add(new DailyForecast(
                DateOnly.ParseExact(times[i].GetString()!, "yyyy-MM-dd", Inv),
                IntOrDefault(codes[i]),
                DoubleOrDefault(maxes[i]),
                DoubleOrDefault(mins[i])));
        }

        return new WeatherData(
            DoubleOrDefault(current.GetProperty("temperature_2m")),
            DoubleOrDefault(current.GetProperty("apparent_temperature")),
            IntOrDefault(current.GetProperty("relative_humidity_2m")),
            DoubleOrDefault(current.GetProperty("wind_speed_10m")),
            IntOrDefault(current.GetProperty("weather_code")),
            IntOrDefault(current.GetProperty("is_day"), 1) == 1,
            days);
    }

    private static double DoubleOrDefault(JsonElement e) =>
        e.ValueKind == JsonValueKind.Number ? e.GetDouble() : 0;

    private static int IntOrDefault(JsonElement e, int fallback = 0) =>
        e.ValueKind == JsonValueKind.Number ? (int)Math.Round(e.GetDouble()) : fallback;
}

/// <summary>WMO hava kodlarını Türkçe açıklama ve simgeye çevirir.</summary>
public static class WeatherCodes
{
    public static (string Text, string Icon) Describe(int code, bool isDay = true) => code switch
    {
        0 => (L.T("Açık", "Weather"), isDay ? "☀" : "🌙"),
        1 => (L.T("Az bulutlu"), isDay ? "🌤" : "🌙"),
        2 => (L.T("Parçalı bulutlu"), "⛅"),
        3 => (L.T("Kapalı", "Weather"), "☁"),
        45 or 48 => (L.T("Sisli"), "🌫"),
        51 or 53 or 55 => (L.T("Çisenti"), "🌦"),
        56 or 57 => (L.T("Dondurucu çisenti"), "🌧"),
        61 => (L.T("Hafif yağmur"), "🌦"),
        63 => (L.T("Yağmurlu"), "🌧"),
        65 => (L.T("Şiddetli yağmur"), "🌧"),
        66 or 67 => (L.T("Dondurucu yağmur"), "🌧"),
        71 => (L.T("Hafif kar"), "🌨"),
        73 => (L.T("Karlı"), "❄"),
        75 => (L.T("Yoğun kar"), "❄"),
        77 => (L.T("Kar taneleri"), "🌨"),
        80 or 81 => (L.T("Sağanak"), "🌦"),
        82 => (L.T("Şiddetli sağanak"), "⛈"),
        85 or 86 => (L.T("Kar sağanağı"), "🌨"),
        95 => (L.T("Gök gürültülü fırtına"), "⛈"),
        96 or 99 => (L.T("Dolulu fırtına"), "⛈"),
        _ => (L.T("Bilinmiyor"), "•"),
    };
}

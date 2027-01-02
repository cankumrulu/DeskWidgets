using System.Text.RegularExpressions;

namespace DeskWidgets.Core;

/// <summary>Kullanıcının yazdığı zaman: "ss:dd" (geçtiyse yarın) ya da "gg.aa ss:dd" (geçtiyse gelecek yıl).</summary>
internal static class TimeInput
{
    private const string Pattern = @"(?:(\d{1,2})[./](\d{1,2})\s+)?(\d{1,2})[:.](\d{2})";

    internal static DateTime? Parse(string? text, DateTime now)
    {
        var match = Regex.Match(text ?? "", $@"^\s*{Pattern}\s*$");
        return match.Success ? Read(match, now) : null;
    }

    /// <summary>Zamanın ardından açıklama: "15:30 diş hekimi".</summary>
    internal static Reminder? ParseEntry(string? text, DateTime now)
    {
        var match = Regex.Match(text ?? "", $@"^\s*{Pattern}\s+(?<what>\S.*?)\s*$");
        return match.Success && Read(match, now) is { } when ? new Reminder(when, match.Groups["what"].Value) : null;
    }

    private static DateTime? Read(Match match, DateTime now)
    {
        int hour = int.Parse(match.Groups[3].Value), minute = int.Parse(match.Groups[4].Value);
        if (hour > 23 || minute > 59) return null;
        if (!match.Groups[1].Success)
        {
            var today = now.Date.AddHours(hour).AddMinutes(minute);
            return today > now ? today : today.AddDays(1);
        }
        int day = int.Parse(match.Groups[1].Value), month = int.Parse(match.Groups[2].Value);
        if (month is < 1 or > 12 || day < 1) return null;
        for (int year = now.Year; year <= now.Year + 1; year++)
        {
            if (day > DateTime.DaysInMonth(year, month)) continue;
            var date = new DateTime(year, month, day, hour, minute, 0);
            if (date > now) return date;
        }
        return null;
    }
}

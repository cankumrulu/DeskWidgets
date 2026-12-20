using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DeskWidgets.Tools;

/// <summary>Takvimdeki tek bir olay (yerel saatle). Tüm gün olaylarında <see cref="Start"/> günün başıdır.</summary>
public sealed record CalendarEvent(string Title, DateTime Start, DateTime End, bool AllDay, string? Location, string? JoinUrl);

/// <summary>
/// iCalendar (.ics) okuyucu: Google/Outlook "gizli adres" takvimleri için. Yinelenen olayları (RRULE: günlük, haftalık,
/// aylık, yıllık, saatlik, dakikalık; INTERVAL, COUNT, UNTIL, BY… kuralları, WKST), istisnaları (EXDATE), değişen tekil örnekleri (RECURRENCE-ID),
/// saat dilimlerini (TZID, UTC) ve tüm gün olaylarını çözer.
/// </summary>
public static class IcsCalendar
{
    private sealed record Prop(string Name, Dictionary<string, string> Parameters, string Value);

    private static readonly Regex JoinPattern = new(
        @"https://(?:meet\.google\.com/[\w\-/?=&.%]+|[\w.\-]*zoom\.us/[\w\-/?=&.%]+|teams\.microsoft\.com/l/meetup-join/[^\s<>""\\]+|teams\.live\.com/meet/[^\s<>""\\]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// <paramref name="from"/> ile <paramref name="to"/> arasında başlayan ya da o aralıkla çakışan olayları döndürür (yineleyenler açılmış),
    /// başlangıca göre sıralı. Bozuk bir olay tüm listeyi bozmaz, atlanır.
    /// </summary>
    public static List<CalendarEvent> Parse(string ics, DateTime from, DateTime to)
    {
        var result = new List<CalendarEvent>();
        var blocks = Blocks(Unfold(ics));
        // Değişen tekil örnekler: UID + özgün başlangıç → asıl olayın o örneği yerine geçer.
        var overridden = new HashSet<(string, DateTime)>();
        var parsed = new List<(List<Prop> Props, string Uid, DateTime? RecurrenceId)>();
        foreach (var props in blocks)
        {
            string uid = Get(props, "UID")?.Value ?? "";
            DateTime? recurrence = null;
            if (Get(props, "RECURRENCE-ID") is { } rid && ReadTime(rid, out var rdt, out _, out _)) recurrence = rdt;
            if (recurrence is { } r) overridden.Add((uid, r));
            parsed.Add((props, uid, recurrence));
        }

        foreach (var (props, uid, recurrence) in parsed)
        {
            try
            {
                if (Get(props, "STATUS")?.Value.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase) == true) continue;
                if (Get(props, "DTSTART") is not { } startProp || !ReadTime(startProp, out var start, out bool allDay, out var zone)) continue;
                DateTime end = Get(props, "DTEND") is { } endProp && ReadTime(endProp, out var e, out _, out _) ? e
                    : Get(props, "DURATION") is { } duration ? start + ParseDuration(duration.Value)
                    : allDay ? start.AddDays(1) : start;
                if (end < start) end = start;

                string title = Unescape(Get(props, "SUMMARY")?.Value ?? "(başlıksız)");
                string? location = Get(props, "LOCATION")?.Value is { Length: > 0 } l ? Unescape(l) : null;
                string? join = FindJoin(props);

                var starts = new List<DateTime>();
                if (Get(props, "RRULE") is { } rule && recurrence is null)
                {
                    var excluded = new HashSet<DateTime>();
                    foreach (var ex in props.Where(p => p.Name == "EXDATE"))
                        foreach (var v in ex.Value.Split(','))
                            if (ReadTime(new Prop("EXDATE", ex.Parameters, v), out var x, out _, out var exZone))
                                excluded.Add(exZone is not null && zone is not null && exZone != zone ? TimeZoneInfo.ConvertTime(x, exZone, zone) : x);
                    // Kural, olayın kendi saat dilimindeki duvar saatiyle işler (yaz saati kayması olmaz).
                    foreach (var occurrence in Expand(rule.Value, startProp, start, zone, ToWall(from, zone, allDay).AddDays(-1), ToWall(to, zone, allDay).AddDays(1)))
                        if (!excluded.Contains(occurrence) && !overridden.Contains((uid, occurrence))) starts.Add(occurrence);
                }
                else
                {
                    starts.Add(start);
                }

                var length = end - start;
                foreach (var s in starts)
                {
                    var local = FromWall(s, zone, allDay);
                    var localEnd = allDay ? local + length : FromWall(s + length, zone, allDay);
                    if (localEnd < from && local < from) continue;
                    if (local > to) continue;
                    result.Add(new CalendarEvent(title, local, localEnd, allDay, location, join));
                }
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException or OverflowException)
            {
                // Tek bir bozuk olay geri kalanı etkilemesin.
            }
        }
        return result.OrderBy(x => x.Start).ThenBy(x => x.Title).ToList();
    }

    /// <summary>Takvimin kendi adı (X-WR-CALNAME); yoksa null.</summary>
    public static string? CalendarName(string ics)
    {
        var line = Unfold(ics).FirstOrDefault(l => l.StartsWith("X-WR-CALNAME", StringComparison.OrdinalIgnoreCase));
        if (line is null || ParseLine(line) is not { } prop) return null;
        var name = Unescape(prop.Value).Replace('\n', ' ').Trim();
        return name.Length == 0 ? null : name.Length > 40 ? name[..40] + "…" : name;
    }

    // ---- Satır ve blok işleme ----

    private static List<string> Unfold(string text)
    {
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t') && lines.Count > 0) lines[^1] += raw[1..];
            else lines.Add(raw);
        }
        return lines;
    }

    /// <summary>Her VEVENT için özellik listesi (iç içe VALARM satırları atlanır).</summary>
    private static List<List<Prop>> Blocks(List<string> lines)
    {
        var all = new List<List<Prop>>();
        List<Prop>? current = null;
        int nested = 0;
        foreach (var line in lines)
        {
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase)) { current = new List<Prop>(); nested = 0; continue; }
            if (current is null) continue;
            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase)) { all.Add(current); current = null; continue; }
            if (line.StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase)) { nested++; continue; }
            if (line.StartsWith("END:", StringComparison.OrdinalIgnoreCase)) { nested--; continue; }
            if (nested > 0 || ParseLine(line) is not { } prop) continue;
            current.Add(prop);
        }
        return all;
    }

    private static Prop? ParseLine(string line)
    {
        // Parametre değerleri tırnak içinde ":" taşıyabilir; ilk tırnak dışı ":" ayırıcıdır.
        bool quoted = false;
        int colon = -1;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            else if (line[i] == ':' && !quoted) { colon = i; break; }
        }
        if (colon <= 0) return null;
        var head = line[..colon].Split(';');
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in head.Skip(1))
        {
            int eq = part.IndexOf('=');
            if (eq > 0) parameters[part[..eq]] = part[(eq + 1)..].Trim('"');
        }
        return new Prop(head[0].ToUpperInvariant(), parameters, line[(colon + 1)..]);
    }

    private static Prop? Get(List<Prop> props, string name) => props.FirstOrDefault(p => p.Name == name);

    private static string Unescape(string text) =>
        text.Replace("\\n", "\n").Replace("\\N", "\n").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");

    private static string? FindJoin(List<Prop> props)
    {
        foreach (var name in new[] { "X-GOOGLE-CONFERENCE", "URL", "LOCATION", "DESCRIPTION", "X-MICROSOFT-SKYPETEAMSMEETINGURL" })
            foreach (var prop in props.Where(p => p.Name == name))
            {
                var text = Unescape(prop.Value);
                if (name is "X-GOOGLE-CONFERENCE" or "URL" or "X-MICROSOFT-SKYPETEAMSMEETINGURL" && text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return text.Trim();
                var match = JoinPattern.Match(text);
                if (match.Success) return match.Value.TrimEnd('.', ',', ')', ';');
            }
        return null;
    }

    // ---- Zaman ----

    /// <summary>Özellik değerini okur. <paramref name="zone"/>: null = yüzen yerel saat, UTC ya da TZID'nin dilimi.</summary>
    private static bool ReadTime(Prop prop, out DateTime value, out bool allDay, out TimeZoneInfo? zone)
    {
        value = default;
        allDay = false;
        zone = null;
        string text = prop.Value.Trim();
        if (prop.Parameters.TryGetValue("VALUE", out var kind) && kind.Equals("DATE", StringComparison.OrdinalIgnoreCase) || text.Length == 8)
        {
            allDay = true;
            return DateTime.TryParseExact(text[..Math.Min(8, text.Length)], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
        }
        bool utc = text.EndsWith('Z');
        if (utc) text = text[..^1];
        if (!DateTime.TryParseExact(text, new[] { "yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out value)) return false;
        if (utc) zone = TimeZoneInfo.Utc;
        else if (prop.Parameters.TryGetValue("TZID", out var tzid)) zone = FindZone(tzid);
        return true;
    }

    private static TimeZoneInfo? FindZone(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return null; } // Bilinmeyen dilim: yerel saat say.
    }

    /// <summary>Yerel zamanı olayın dilimindeki duvar saatine çevirir (aralık sınırı için).</summary>
    private static DateTime ToWall(DateTime local, TimeZoneInfo? zone, bool allDay) =>
        allDay || zone is null ? local : TimeZoneInfo.ConvertTime(local, TimeZoneInfo.Local, zone);

    private static DateTime FromWall(DateTime wall, TimeZoneInfo? zone, bool allDay)
    {
        if (allDay || zone is null) return wall;
        if (zone.IsInvalidTime(wall)) wall = wall.AddHours(1);
        return TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(wall, DateTimeKind.Unspecified), zone, TimeZoneInfo.Local);
    }

    private static TimeSpan ParseDuration(string text)
    {
        var m = Regex.Match(text, @"^(-)?P(?:(\d+)W)?(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?)?$");
        if (!m.Success) return TimeSpan.Zero;
        int G(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
        var span = new TimeSpan(G(2) * 7 + G(3), G(4), G(5), G(6));
        return m.Groups[1].Success ? -span : span;
    }

    // ---- Yineleme ----

    private static readonly Dictionary<string, DayOfWeek> Days = new()
    {
        ["MO"] = DayOfWeek.Monday, ["TU"] = DayOfWeek.Tuesday, ["WE"] = DayOfWeek.Wednesday, ["TH"] = DayOfWeek.Thursday,
        ["FR"] = DayOfWeek.Friday, ["SA"] = DayOfWeek.Saturday, ["SU"] = DayOfWeek.Sunday,
    };

    private static IEnumerable<DateTime> Expand(string rule, Prop startProp, DateTime start, TimeZoneInfo? zone, DateTime windowStart, DateTime windowEnd)
    {
        var parts = rule.Split(';').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0].ToUpperInvariant(), p => p[1], StringComparer.OrdinalIgnoreCase);
        string freq = parts.GetValueOrDefault("FREQ", "").ToUpperInvariant();
        int interval = Math.Max(1, parts.TryGetValue("INTERVAL", out var iv) && int.TryParse(iv, out var i0) ? i0 : 1);
        int count = parts.TryGetValue("COUNT", out var cv) && int.TryParse(cv, out var c0) ? c0 : int.MaxValue;
        DateTime? until = null;
        if (parts.TryGetValue("UNTIL", out var uv) && ReadTime(new Prop("UNTIL", new Dictionary<string, string>(), uv), out var u, out bool untilDay, out var untilZone))
        {
            // UNTIL çoğunlukla UTC'dir; olayın duvar saatine çevir. Tarih biçiminde o günün sonuna kadar.
            until = untilDay ? u.AddDays(1).AddTicks(-1) : untilZone is null ? u : ToWall(TimeZoneInfo.ConvertTime(u, untilZone, TimeZoneInfo.Local), zone, false);
        }
        var byDay = parts.TryGetValue("BYDAY", out var bd)
            ? bd.Split(',').Select(ParseByDay).Where(x => x.Day.HasValue).Select(x => (x.Ordinal, Day: x.Day!.Value)).ToList()
            : new List<(int Ordinal, DayOfWeek Day)>();
        List<int> Numbers(string key) => parts.TryGetValue(key, out var text)
            ? text.Split(',').Select(s => int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : 0).Where(n => n != 0).ToList()
            : new List<int>();
        var byMonthDay = Numbers("BYMONTHDAY");
        var byMonth = Numbers("BYMONTH");
        var bySetPos = Numbers("BYSETPOS");
        var byWeekNo = Numbers("BYWEEKNO");
        var byYearDay = Numbers("BYYEARDAY");
        var weekStart = parts.TryGetValue("WKST", out var wk) && Days.TryGetValue(wk.Trim().ToUpperInvariant(), out var first) ? first : DayOfWeek.Monday;

        if (freq is "HOURLY" or "MINUTELY")
        {
            foreach (var at in ExpandShort()) yield return at;
            yield break;
        }
        if (freq is not ("DAILY" or "WEEKLY" or "MONTHLY" or "YEARLY")) yield break;

        var time = start.TimeOfDay;
        var firstDay = start.Date;
        DateTime WeekOf(DateTime d) => d.AddDays(-(((int)d.DayOfWeek - (int)weekStart + 7) % 7));

        int produced = 0;
        for (int period = 0; period < 40000; period++)
        {
            // Dönem (gün, hafta, ay, yıl) içindeki uygun günler; BYSETPOS bu kümenin içinden seçer.
            DateTime periodStart;
            List<DateTime> days;
            int step = checked(period * interval);
            switch (freq)
            {
                case "DAILY":
                    periodStart = firstDay.AddDays(step);
                    days = new List<DateTime>();
                    if (byDay.Count == 0 || byDay.Any(x => x.Day == periodStart.DayOfWeek))
                        if (byMonthDay.Count == 0 || MatchesDayNumber(periodStart)) days.Add(periodStart);
                    break;
                case "WEEKLY":
                    periodStart = WeekOf(firstDay).AddDays(checked(step * 7));
                    days = Range(periodStart, 7).Where(d => byDay.Count == 0 ? d.DayOfWeek == start.DayOfWeek : byDay.Any(x => x.Day == d.DayOfWeek)).ToList();
                    break;
                case "MONTHLY":
                    periodStart = new DateTime(start.Year, start.Month, 1).AddMonths(step);
                    days = Range(periodStart, DateTime.DaysInMonth(periodStart.Year, periodStart.Month)).Where(MatchesMonthDay).ToList();
                    break;
                default: // YEARLY
                    periodStart = new DateTime(start.Year + step, 1, 1);
                    days = YearDays(periodStart.Year);
                    break;
            }
            // Hafta numarası yıl sınırının birkaç gün öncesine taşabilir.
            var earliest = byWeekNo.Count > 0 ? periodStart.AddDays(-3) : periodStart;
            if (earliest > windowEnd || (until is { } last && earliest > last)) yield break;

            if (byMonth.Count > 0 && byWeekNo.Count == 0) days = days.Where(d => byMonth.Contains(d.Month)).ToList();
            if (bySetPos.Count > 0)
                days = bySetPos.Select(n => n > 0 ? n - 1 : days.Count + n).Where(n => n >= 0 && n < days.Count).Distinct().OrderBy(n => n).Select(n => days[n]).ToList();

            foreach (var day in days)
            {
                if (day < firstDay) continue;
                var at = day + time;
                if (until is { } limit && at > limit) yield break;
                if (at > windowEnd) yield break;
                if (++produced > count) yield break;
                if (at >= windowStart) yield return at;
            }
        }

        static IEnumerable<DateTime> Range(DateTime from, int length) => Enumerable.Range(0, length).Select(i => from.AddDays(i));

        bool MatchesDayNumber(DateTime d)
        {
            int daysInMonth = DateTime.DaysInMonth(d.Year, d.Month);
            return byMonthDay.Any(n => n > 0 ? d.Day == n : d.Day == daysInMonth + 1 + n);
        }

        // Sıra sayılı gün ("2. salı", "son cuma"): index 0 tabanlı gün, length ayın ya da yılın uzunluğu.
        bool MatchesByDay(DateTime d, int index, int length) => byDay.Any(x =>
            x.Day == d.DayOfWeek && (x.Ordinal == 0 || (x.Ordinal > 0 ? index / 7 + 1 == x.Ordinal : (length - 1 - index) / 7 + 1 == -x.Ordinal)));

        bool MatchesMonthDay(DateTime d)
        {
            if (byMonthDay.Count == 0 && byDay.Count == 0) return d.Day == start.Day;
            return (byMonthDay.Count == 0 || MatchesDayNumber(d))
                && (byDay.Count == 0 || MatchesByDay(d, d.Day - 1, DateTime.DaysInMonth(d.Year, d.Month)));
        }

        // Yılın ilk haftası, o yıldan en az dört gün içeren haftadır.
        DateTime WeekOne(int year) => WeekOf(new DateTime(year, 1, 4));

        List<DateTime> YearDays(int year)
        {
            var january = new DateTime(year, 1, 1);
            int length = DateTime.IsLeapYear(year) ? 366 : 365;
            if (byWeekNo.Count > 0)
            {
                var one = WeekOne(year);
                int weeks = (WeekOne(year + 1) - one).Days / 7;
                return byWeekNo.Select(n => n > 0 ? n : weeks + 1 + n).Where(n => n >= 1 && n <= weeks).Distinct().OrderBy(n => n)
                    .SelectMany(n => Range(one.AddDays((n - 1) * 7), 7))
                    .Where(d => byDay.Count == 0 ? d.DayOfWeek == start.DayOfWeek : byDay.Any(x => x.Day == d.DayOfWeek)).ToList();
            }
            var all = Range(january, length);
            if (byYearDay.Count > 0)
                return all.Where(d => byYearDay.Any(n => n > 0 ? d.DayOfYear == n : d.DayOfYear == length + 1 + n)
                    && (byDay.Count == 0 || byDay.Any(x => x.Day == d.DayOfWeek))).ToList();
            if (byDay.Count == 0 && byMonthDay.Count == 0)
                return all.Where(d => d.Day == start.Day && (byMonth.Count > 0 || d.Month == start.Month)).ToList();
            // BYMONTH yoksa "20. pazartesi" yılın tamamında sayılır.
            if (byMonth.Count == 0 && byMonthDay.Count == 0) return all.Where(d => MatchesByDay(d, d.DayOfYear - 1, length)).ToList();
            return all.Where(MatchesMonthDay).ToList();
        }

        IEnumerable<DateTime> ExpandShort()
        {
            var step = freq == "HOURLY" ? TimeSpan.FromHours(interval) : TimeSpan.FromMinutes(interval);
            var byHour = parts.TryGetValue("BYHOUR", out var bh) ? bh.Split(',').Select(s => int.TryParse(s, out var n) ? n : -1).ToList() : new List<int>();
            // Sayı sınırı yoksa yıllar öncesinden tek tek gelmeye gerek yok.
            long index = count == int.MaxValue && windowStart > start ? (windowStart - start).Ticks / step.Ticks : 0;
            int made = 0, emitted = 0;
            for (int guard = 0; guard < 2_000_000 && emitted < 5000; guard++, index++)
            {
                var at = start + TimeSpan.FromTicks(checked(index * step.Ticks));
                if (at > windowEnd || (until is { } limit && at > limit)) yield break;
                if (byHour.Count > 0 && !byHour.Contains(at.Hour)) continue;
                if (byDay.Count > 0 && !byDay.Any(x => x.Day == at.DayOfWeek)) continue;
                if (byMonth.Count > 0 && !byMonth.Contains(at.Month)) continue;
                if (byMonthDay.Count > 0 && !byMonthDay.Any(n => n > 0 ? at.Day == n : at.Day == DateTime.DaysInMonth(at.Year, at.Month) + 1 + n)) continue;
                if (++made > count) yield break;
                if (at < windowStart) continue;
                emitted++;
                yield return at;
            }
        }
    }

    private static (int Ordinal, DayOfWeek? Day) ParseByDay(string text)
    {
        text = text.Trim().ToUpperInvariant();
        if (text.Length < 2) return (0, null);
        var name = text[^2..];
        int ordinal = text.Length > 2 && int.TryParse(text[..^2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : 0;
        return Days.TryGetValue(name, out var day) ? (ordinal, day) : (0, null);
    }
}

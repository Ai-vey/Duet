using System.Globalization;
using Duet.Shared.Contracts;

namespace Duet.Shared;

/// <summary>Разворачивание RRULE (DAILY/WEEKLY/MONTHLY/YEARLY, INTERVAL, COUNT, UNTIL, BYDAY)
/// для отображения повторяющихся событий календаря.</summary>
public static class RruleExpander
{
    public static IReadOnlyList<DateTime> Occurrences(EventDto evt, DateTime fromDate, DateTime toDate)
    {
        var start = evt.StartAt.ToLocalTime().DateTime.Date;
        if (evt.DeletedAt is not null || toDate < start) return [];

        var exdates = (evt.RecurrenceExdates ?? [])
            .Select(x => x.ToLocalTime().DateTime.Date).ToHashSet();

        // Разовое событие без RRULE происходит ровно один раз в день начала.
        if (string.IsNullOrWhiteSpace(evt.Rrule))
            return start >= fromDate && !exdates.Contains(start) ? [start] : [];

        var freq = "DAILY";
        var interval = 1;
        var count = int.MaxValue;
        var until = DateTime.MaxValue;
        HashSet<DayOfWeek>? byDay = null;

        foreach (var part in evt.Rrule.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            switch (kv[0].ToUpperInvariant())
            {
                case "FREQ": freq = kv[1].ToUpperInvariant(); break;
                case "INTERVAL" when int.TryParse(kv[1], out var i) && i > 0: interval = i; break;
                case "COUNT" when int.TryParse(kv[1], out var c) && c > 0: count = c; break;
                case "UNTIL" when DateTime.TryParseExact(kv[1],
                    ["yyyyMMdd", "yyyy-MM-dd", "yyyyMMdd'T'HHmmss'Z'", "o"],
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var u): until = u.Date; break;
                case "BYDAY": byDay = kv[1].Split(',')
                    .Select(x => ParseDay(x.Trim().ToUpperInvariant()))
                    .Where(x => x is not null).Select(x => x!.Value).ToHashSet();
                    break;
            }
        }

        var result = new List<DateTime>();
        var seen = 0;

        void Add(DateTime date)
        {
            if (seen >= count || date > until) return;
            seen++;
            if (date >= fromDate && date <= toDate && !exdates.Contains(date))
                result.Add(date);
        }

        if (freq == "WEEKLY" && byDay is not null)
        {
            var weekStart = StartOfWeek(start);
            var ordered = Enum.GetValues<DayOfWeek>().Where(byDay.Contains).ToList();
            for (var w = 0; w < 520 && seen < count; w++)
            {
                var week = weekStart.AddDays(7 * interval * w);
                foreach (var day in ordered)
                {
                    var date = week.AddDays(((int)day + 6) % 7);
                    if (date >= start) Add(date);
                }
                if (week > toDate) break;
            }
        }
        else
        {
            var current = start;
            for (var guard = 0; guard < 2000 && seen < count && current <= toDate; guard++)
            {
                Add(current);
                current = freq switch
                {
                    "WEEKLY" => current.AddDays(7 * interval),
                    "MONTHLY" => current.AddMonths(interval),
                    "YEARLY" => current.AddYears(interval),
                    _ => current.AddDays(interval)
                };
            }
        }
        result.Sort();
        return result;
    }

    private static DateTime StartOfWeek(DateTime date) =>
        date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private static DayOfWeek? ParseDay(string value) => value[^2..] switch
    {
        "MO" => DayOfWeek.Monday,
        "TU" => DayOfWeek.Tuesday,
        "WE" => DayOfWeek.Wednesday,
        "TH" => DayOfWeek.Thursday,
        "FR" => DayOfWeek.Friday,
        "SA" => DayOfWeek.Saturday,
        "SU" => DayOfWeek.Sunday,
        _ => null
    };
}

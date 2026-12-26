namespace Duet.Shared.Couple;

/// <summary>Чистая доменная логика парных фич: отсчёт годовщин и стрики (UTC-даты).</summary>
public static class CoupleFeatureRules
{
    /// <summary>
    /// Следующая дата ежегодного события (29 февраля переносится на 28 февраля в невисокосном году),
    /// не раньше today. Возвращает также число полных лет.
    /// </summary>
    public static (DateOnly NextDate, int YearsCount, int DaysUntil) NextOccurrence(
        DateOnly original, DateOnly today)
    {
        var year = today.Year;
        while (true)
        {
            var day = original.Day == 29 && !DateTime.IsLeapYear(year) ? 28 : original.Day;
            var candidate = new DateOnly(year, original.Month, day);
            if (candidate >= today)
            {
                var years = Math.Max(0, year - original.Year);
                return (candidate, years, candidate.DayNumber - today.DayNumber);
            }
            year++;
        }
    }

    /// <summary>
    /// Текущая серия дней подряд (заканчивается сегодня или вчера) и лучшая серия за всё время.
    /// Повторы одного дня схлопываются; даты в будущем игнорируются.
    /// </summary>
    public static (int Current, int Best) ComputeStreak(IEnumerable<DateOnly> activityDates, DateOnly today)
    {
        var days = activityDates.Where(d => d <= today).Distinct().OrderBy(d => d).ToList();
        if (days.Count == 0) return (0, 0);

        var best = 1;
        var run = 1;
        for (var i = 1; i < days.Count; i++)
        {
            run = days[i].DayNumber - days[i - 1].DayNumber == 1 ? run + 1 : 1;
            best = Math.Max(best, run);
        }

        var last = days[^1];
        var current = last == today || last == today.AddDays(-1) ? run : 0;
        return (current, best);
    }
}

using Duet.Shared;
using Duet.Shared.Contracts;

namespace Duet.Domain.Tests;

/// <summary>Проверки разворачивания RRULE и исключений для календаря.</summary>
public sealed class RruleExpanderTests
{
    private static EventDto Evt(DateTimeOffset start, string? rrule, IReadOnlyList<DateTimeOffset>? exdates = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Событие", null, start, null,
            false, null, rrule, exdates, null, 1, start, start);

    [Fact]
    public void Yearly_RepeatsOnSameDateAndRespectsExdate()
    {
        var start = new DateTimeOffset(2025, 6, 15, 12, 0, 0, TimeSpan.Zero);
        var exdate = new DateTimeOffset(2027, 6, 15, 12, 0, 0, TimeSpan.Zero);
        var evt = Evt(start, "FREQ=YEARLY", [exdate]);
        var from = new DateTime(2025, 1, 1);
        var to = new DateTime(2028, 12, 31);

        var dates = RruleExpander.Occurrences(evt, from, to);
        Assert.Equal(3, dates.Count);
        Assert.Contains(new DateTime(2025, 6, 15), dates);
        Assert.Contains(new DateTime(2026, 6, 15), dates);
        Assert.DoesNotContain(new DateTime(2027, 6, 15), dates);
        Assert.Contains(new DateTime(2028, 6, 15), dates);
    }

    [Fact]
    public void WeeklyByDay_AndCount_AreHonored()
    {
        var start = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero); // вторник
        var evt = Evt(start, "FREQ=WEEKLY;INTERVAL=1;BYDAY=MO,WE;COUNT=4");
        var dates = RruleExpander.Occurrences(evt, new DateTime(2026, 12, 1), new DateTime(2026, 12, 31));

        Assert.Equal(4, dates.Count);
        Assert.Equal(new DateTime(2026, 12, 2), dates[0]); // среда
        Assert.Equal(new DateTime(2026, 12, 7), dates[1]); // понедельник
    }

    [Fact]
    public void OneTimeEvent_WithoutRrule_AppearsOnlyOnItsStartDate()
    {
        var start = new DateTimeOffset(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
        var evt = Evt(start, null);
        var from = new DateTime(2026, 12, 1);
        var to = new DateTime(2027, 1, 31);

        var dates = RruleExpander.Occurrences(evt, from, to);
        Assert.Equal([new DateTime(2026, 12, 26)], dates);
        Assert.Empty(RruleExpander.Occurrences(evt, new DateTime(2026, 12, 27), to));
        Assert.Empty(RruleExpander.Occurrences(evt, from, new DateTime(2026, 12, 25)));
    }

    [Fact]
    public void Count_IsHonoredForPartialWindow()
    {
        var start = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var evt = Evt(start, "FREQ=DAILY;COUNT=3");
        var dates = RruleExpander.Occurrences(evt, new DateTime(2026, 1, 2), new DateTime(2026, 1, 10));
        Assert.Equal([new DateTime(2026, 1, 2), new DateTime(2026, 1, 3)], dates);
    }

    [Fact]
    public void Until_AndDeletedEvent_AreHonored()
    {
        var start = new DateTimeOffset(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var evt = Evt(start, "FREQ=DAILY;UNTIL=20260103");
        var dates = RruleExpander.Occurrences(evt, new DateTime(2026, 1, 1), new DateTime(2026, 1, 10));
        Assert.Equal(3, dates.Count);

        var deleted = new EventDto(evt.Id, evt.CoupleId, evt.CreatedBy, evt.Title, null, start,
            null, false, null, "FREQ=DAILY", null, start, 1, start, start);
        Assert.Empty(RruleExpander.Occurrences(deleted, new DateTime(2026, 1, 1), new DateTime(2026, 1, 10)));
    }
}

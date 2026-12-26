using Duet.Server.Domain;

namespace Duet.Domain.Tests;

public sealed class LwwRulesTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid OriginA = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid OriginB = Guid.Parse("00000000-0000-0000-0000-000000000002");

    [Fact]
    public void HigherVersionWinsRegardlessOfTime()
    {
        var current = new LwwStamp(5, BaseTime.AddMinutes(10), OriginB);
        var incoming = new LwwStamp(6, BaseTime, OriginA);
        Assert.True(LwwRules.ShouldApply(incoming, current));
        Assert.False(LwwRules.ShouldApply(current, incoming));
    }

    [Fact]
    public void EqualVersion_LaterUtcWins()
    {
        var current = new LwwStamp(5, BaseTime, OriginB);
        var incoming = new LwwStamp(5, BaseTime.AddSeconds(1), OriginA);
        Assert.True(LwwRules.ShouldApply(incoming, current));
        Assert.False(LwwRules.ShouldApply(current, incoming));
    }

    [Fact]
    public void EqualVersionAndTime_DeterministicTieBreak()
    {
        var a = new LwwStamp(5, BaseTime, OriginA);
        var b = new LwwStamp(5, BaseTime, OriginB);
        Assert.True(LwwRules.ShouldApply(b, a));
        Assert.False(LwwRules.ShouldApply(a, b));
    }

    [Fact]
    public void NextVersion_IncrementsMonotonically()
    {
        Assert.Equal(2L, LwwRules.NextVersion(1));
        Assert.Equal(43L, LwwRules.NextVersion(42));
    }
}

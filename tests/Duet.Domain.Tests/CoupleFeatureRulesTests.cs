using System.Text;
using Duet.Shared.Couple;
using Duet.Shared.Crypto;

namespace Duet.Domain.Tests;

/// <summary>Проверки отсчёта годовщин, стриков и E2E-шифрования капсулы года.</summary>
public sealed class CoupleFeatureRulesTests
{
    [Fact]
    public void NextOccurrence_MovesToNextYearAfterPassedDate()
    {
        var original = new DateOnly(2020, 6, 15);
        var (next, years, days) = CoupleFeatureRules.NextOccurrence(original, new DateOnly(2026, 6, 15));
        Assert.Equal(new DateOnly(2026, 6, 15), next);
        Assert.Equal(6, years);
        Assert.Equal(0, days);

        (next, years, days) = CoupleFeatureRules.NextOccurrence(original, new DateOnly(2026, 6, 16));
        Assert.Equal(new DateOnly(2027, 6, 15), next);
        Assert.Equal(7, years);
        Assert.Equal(364, days);
    }

    [Fact]
    public void NextOccurrence_LeapDay_FallsBackToFeb28()
    {
        var (next, years, days) = CoupleFeatureRules.NextOccurrence(
            new DateOnly(2020, 2, 29), new DateOnly(2026, 1, 1));
        Assert.Equal(new DateOnly(2026, 2, 28), next);
        Assert.Equal(6, years);
        Assert.Equal(58, days);
    }

    [Fact]
    public void ComputeStreak_CountsCurrentAndBestRuns()
    {
        var today = new DateOnly(2026, 12, 25);
        var dates = new[]
        {
            new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 20),
            new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 22),
            new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 25),
            new DateOnly(2026, 12, 30)
        };
        var (current, best) = CoupleFeatureRules.ComputeStreak(dates, today);
        Assert.Equal(2, current);
        Assert.Equal(3, best);
        Assert.Equal((0, 0), CoupleFeatureRules.ComputeStreak([], today));
    }

    [Fact]
    public void CapsuleCrypto_RoundTrip_AndRejectsWrongPasswordOrTampering()
    {
        var plaintext = Encoding.UTF8.GetBytes("Наши воспоминания 2026 ♡");
        var blob = CapsuleCrypto.Seal(plaintext, "long-capsule-password");
        Assert.Equal(plaintext, CapsuleCrypto.Open(blob, "long-capsule-password"));
        Assert.Throws<System.Security.Cryptography.AuthenticationTagMismatchException>(
            () => CapsuleCrypto.Open(blob, "wrong-password"));
        blob[^1] ^= 1;
        Assert.Throws<System.Security.Cryptography.AuthenticationTagMismatchException>(
            () => CapsuleCrypto.Open(blob, "long-capsule-password"));
    }
}

using Duet.Server.Data.Entities;
using Duet.Server.Domain;
using Duet.Shared.Contracts;

namespace Duet.Domain.Tests;

public sealed class PairingRulesTests
{
    private static readonly DateTimeOffset UtcNow = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Setup_AllowedOnlyBeforeFirstUser()
    {
        Assert.True(PairingRules.CanRunSetup(0).IsValid);
        Assert.Equal(ProblemCodes.SetupAlreadyCompleted, PairingRules.CanRunSetup(1).ErrorCode);
    }

    [Theory]
    [InlineData(0, CoupleStatus.Forming, false, true)]
    [InlineData(1, CoupleStatus.Forming, false, true)]
    [InlineData(2, CoupleStatus.Forming, false, false)]
    [InlineData(1, CoupleStatus.Active, false, false)]
    [InlineData(1, CoupleStatus.Forming, true, false)]
    public void AddMember_EnforcesExactlyTwoAndSingleCouple(
        int currentMembers, CoupleStatus status, bool alreadyInCouple, bool expectedValid)
    {
        var result = PairingRules.CanAddMember(currentMembers, status, alreadyInCouple);
        Assert.Equal(expectedValid, result.IsValid);
        if (!expectedValid)
            Assert.NotNull(result.ErrorCode);
    }

    [Fact]
    public void Invite_ValidFor24HoursAndSingleUse()
    {
        var invite = new Invite
        {
            Id = Guid.NewGuid(),
            CoupleId = Guid.NewGuid(),
            CreatedBy = Guid.NewGuid(),
            CodeHash = new byte[32],
            CreatedAt = UtcNow.AddHours(-1),
            ExpiresAt = UtcNow.AddHours(23)
        };

        Assert.True(PairingRules.CanAcceptInvite(invite, UtcNow, 24).IsValid);
        Assert.Equal(ProblemCodes.InviteInvalidOrExpired,
            PairingRules.CanAcceptInvite(invite, UtcNow.AddHours(24), 24).ErrorCode);

        invite.UsedAt = UtcNow.AddHours(-1);
        Assert.False(PairingRules.CanAcceptInvite(invite, UtcNow, 24).IsValid);

        invite.UsedAt = null;
        invite.RevokedAt = UtcNow.AddHours(-1);
        Assert.False(PairingRules.CanAcceptInvite(invite, UtcNow, 24).IsValid);
    }

    [Fact]
    public void CoupleStatus_BecomesActiveOnlyWithTwoMembers()
    {
        Assert.Equal(CoupleStatus.Forming, PairingRules.ResolveCoupleStatus(0));
        Assert.Equal(CoupleStatus.Forming, PairingRules.ResolveCoupleStatus(1));
        Assert.Equal(CoupleStatus.Active, PairingRules.ResolveCoupleStatus(2));
    }
}

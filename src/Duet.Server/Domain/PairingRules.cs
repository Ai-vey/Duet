using Duet.Server.Data.Entities;
using Duet.Shared.Contracts;

namespace Duet.Server.Domain;

/// <summary>Результат проверки доменного правила пейринга.</summary>
public sealed record RuleResult(bool IsValid, string? ErrorCode = null, string? Message = null)
{
    public static RuleResult Ok() => new(true);
    public static RuleResult Fail(string code, string message) => new(false, code, message);
}

/// <summary>Инварианты пейринга ровно для двух участников.</summary>
public static class PairingRules
{
    /// <summary>Первый запуск: owner создаётся только пока пользователей нет.</summary>
    public static RuleResult CanRunSetup(int existingUserCount) =>
        existingUserCount == 0
            ? RuleResult.Ok()
            : RuleResult.Fail(ProblemCodes.SetupAlreadyCompleted, "Настройка сервера уже выполнена.");

    /// <summary>
    /// В пару можно добавить участника только если в ней меньше двух человек,
    /// пара ещё не active и пользователь не состоит в другой паре.
    /// </summary>
    public static RuleResult CanAddMember(int currentMemberCount, CoupleStatus status, bool userAlreadyInCouple)
    {
        if (userAlreadyInCouple)
            return RuleResult.Fail(ProblemCodes.Forbidden, "Пользователь уже состоит в паре.");

        if (status == CoupleStatus.Active || currentMemberCount >= 2)
            return RuleResult.Fail(ProblemCodes.CoupleFull, "В паре уже ровно два участника.");

        return RuleResult.Ok();
    }

    /// <summary>Одноразовый инвайт действует до истечения TTL и не может быть использован повторно.</summary>
    public static RuleResult CanAcceptInvite(Invite invite, DateTimeOffset utcNow, int inviteTtlHours)
    {
        if (invite.UsedAt is not null || invite.RevokedAt is not null)
            return RuleResult.Fail(ProblemCodes.InviteInvalidOrExpired, "Инвайт-код уже использован или отозван.");

        if (invite.ExpiresAt <= utcNow)
            return RuleResult.Fail(ProblemCodes.InviteInvalidOrExpired, "Срок действия инвайт-кода истёк.");

        if (invite.ExpiresAt - invite.CreatedAt > TimeSpan.FromHours(inviteTtlHours))
            return RuleResult.Fail(ProblemCodes.InviteInvalidOrExpired, "Инвайт-код нарушает лимит TTL.");

        return RuleResult.Ok();
    }

    /// <summary>Пара становится active ровно при двух участниках.</summary>
    public static CoupleStatus ResolveCoupleStatus(int memberCount) =>
        memberCount == 2 ? CoupleStatus.Active : CoupleStatus.Forming;
}

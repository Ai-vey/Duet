namespace Duet.Server.Domain;

/// <summary>Правила блокировки входа после серии неудачных попыток.</summary>
public static class LockoutRules
{
    /// <summary>Возвращает новое число неудач и момент разблокировки (или null).</summary>
    public static (int FailedCount, DateTimeOffset? LockedUntil) RegisterFailure(
        int currentFailedCount, int maxFailedLogins, int lockoutMinutes, DateTimeOffset utcNow)
    {
        var next = currentFailedCount + 1;
        if (next >= maxFailedLogins)
            return (0, utcNow.AddMinutes(lockoutMinutes));
        return (next, null);
    }

    public static bool IsLocked(DateTimeOffset? lockedUntil, DateTimeOffset utcNow) =>
        lockedUntil is not null && lockedUntil > utcNow;
}

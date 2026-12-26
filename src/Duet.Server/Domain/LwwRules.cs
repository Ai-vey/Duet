namespace Duet.Server.Domain;

/// <summary>
/// Порядок версий для LWW: сначала серверная/монотонная version, затем UTC-момент мутации,
/// затем детерминированный tie-break по идентификатору источника.
/// </summary>
public readonly record struct LwwStamp(long Version, DateTimeOffset OccurredAtUtc, Guid OriginId) : IComparable<LwwStamp>
{
    public int CompareTo(LwwStamp other)
    {
        var byVersion = Version.CompareTo(other.Version);
        if (byVersion != 0) return byVersion;

        var byTime = OccurredAtUtc.UtcDateTime.CompareTo(other.OccurredAtUtc.UtcDateTime);
        if (byTime != 0) return byTime;

        return OriginId.CompareTo(other.OriginId);
    }

    public static bool IsNewer(LwwStamp incoming, LwwStamp current) => incoming.CompareTo(current) > 0;
}

/// <summary>Решение конфликта при оффлайн-синхронизации: применяется только более новая запись.</summary>
public static class LwwRules
{
    public static bool ShouldApply(LwwStamp incoming, LwwStamp current) => LwwStamp.IsNewer(incoming, current);

    /// <summary>Следующая версия при Successfully применённом обновлении.</summary>
    public static long NextVersion(long currentVersion) => currentVersion + 1;
}

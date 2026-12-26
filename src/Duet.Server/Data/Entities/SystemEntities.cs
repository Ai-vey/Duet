namespace Duet.Server.Data.Entities;

/// <summary>
/// Аудит изменений: только кто/что/когда/действие и безопасные метаданные.
/// Содержимое сообщений и данные цикла в аудит не пишутся.
/// </summary>
public sealed class AuditLog
{
    public long Id { get; set; }
    public Guid? CoupleId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public Guid? EntityId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? Metadata { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

/// <summary>Незашифрованные пользовательские/паровые настройки приложения (не данные цикла).</summary>
public sealed class Setting
{
    public Guid Id { get; set; }
    public string Scope { get; set; } = "user";
    public Guid OwnerId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = "{}";
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Монотонный поток изменений пары; id serves as delta-sync cursor.</summary>
public sealed class ChangeLogRecord
{
    public long Id { get; set; }
    public Guid CoupleId { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string Op { get; set; } = "upsert";
    public long Version { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

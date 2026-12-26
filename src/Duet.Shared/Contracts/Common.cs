using System.Text.Json.Serialization;

namespace Duet.Shared.Contracts;

/// <summary>Роль пользователя в паре и в админке.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum UserRole
{
    Owner,
    Member
}

/// <summary>Состояние пары: forming — ожидается второй участник, active — ровно два участника.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CoupleStatus
{
    Forming,
    Active
}

/// <summary>Режим исполнителей задачи.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AssigneeMode
{
    Self,
    Partner,
    Joint
}

/// <summary>Статус задачи. У событий статуса выполнения нет.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TaskStatus
{
    Todo,
    InProgress,
    Done
}

/// <summary>Приоритет задачи.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TaskPriority
{
    Low,
    Normal,
    High,
    Urgent
}

/// <summary>Тип сообщения чата.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MessageKind
{
    Text,
    Image,
    Video,
    File,
    Voice,
    Circle
}

/// <summary>Тип вложения.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AttachmentKind
{
    Image,
    Video,
    File,
    Voice,
    Circle
}

/// <summary>Уровень добровольного шаринга данных цикла с партнёром. По умолчанию None.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CycleShareLevel
{
    None,
    Hints,
    Dates
}

/// <summary>Тип сущности в потоке дельта-синхронизации.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SyncEntityType
{
    Task,
    Event,
    Message,
    Attachment,
    CycleProfile,
    CycleEntry,
    CycleShare,
    SharedList,
    SharedListItem,
    Hug,
    WeeklyDigest,
    YearCapsule
}

/// <summary>Операция в потоке дельта-синхронизации.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SyncOperation
{
    Upsert,
    Delete
}

/// <summary>Страница результатов с курсором. Курсор непрозрачен для клиента.</summary>
/// <typeparam name="T">Тип элемента страницы.</typeparam>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    string? NextCursor,
    bool HasMore);

/// <summary>Одна запись потока изменений с сервера.</summary>
public sealed record SyncChange(
    SyncEntityType EntityType,
    Guid EntityId,
    SyncOperation Op,
    long Version,
    object? Payload);

/// <summary>Ответ дельта-синхронизации; cursor передаётся следующим запросом как since.</summary>
public sealed record SyncEnvelope(
    string Cursor,
    bool HasMore,
    IReadOnlyList<SyncChange> Changes);

/// <summary>Машиночитаемые коды ошибок для ProblemDetails.</summary>
public static class ProblemCodes
{
    public const string ValidationFailed = "validation_failed";
    public const string Unauthorized = "unauthorized";
    public const string Forbidden = "forbidden";
    public const string SetupAlreadyCompleted = "setup_already_completed";
    public const string InviteInvalidOrExpired = "invite_invalid_or_expired";
    public const string CoupleFull = "couple_full";
    public const string ConflictVersion = "conflict_version";
    public const string QuotaBlocked = "quota_blocked";
    public const string SmartCheckRequired = "smart_check_required";
    public const string LockedOut = "locked_out";
    public const string NotFound = "not_found";
}

/// <summary>Расширенный ProblemDetails с кодом ошибки и результатами валидации.</summary>
public sealed record ApiProblem(
    string Type,
    string Title,
    int Status,
    string Code,
    string? Detail = null,
    string? TraceId = null,
    IReadOnlyDictionary<string, string[]>? Errors = null);

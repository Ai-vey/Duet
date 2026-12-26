namespace Duet.Shared.Contracts;

/// <summary>Событие календаря (годовщина, свидание); не имеет статуса выполнения.</summary>
public sealed record EventDto(
    Guid Id,
    Guid CoupleId,
    Guid CreatedBy,
    string Title,
    string? Description,
    DateTimeOffset StartAt,
    DateTimeOffset? EndAt,
    bool IsAllDay,
    string? Location,
    string? Rrule,
    IReadOnlyList<DateTimeOffset>? RecurrenceExdates,
    DateTimeOffset? DeletedAt,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Создание или обновление события.</summary>
public sealed record EventUpsertDto(
    Guid ClientGuid,
    string Title,
    string? Description,
    DateTimeOffset StartAt,
    DateTimeOffset? EndAt,
    bool IsAllDay,
    string? Location,
    string? Rrule,
    IReadOnlyList<DateTimeOffset>? RecurrenceExdates,
    long? BaseVersion = null);

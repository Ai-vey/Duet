namespace Duet.Shared.Contracts;

/// <summary>Напоминание с оффсетом в минутах относительно due_at/start_at; отрицательное — до события.</summary>
public sealed record ReminderDto(Guid? Id, int OffsetMinutes);

/// <summary>Задача с исполнителями и напоминаниями; version используется для LWW.</summary>
public sealed record TaskDto(
    Guid Id,
    Guid CoupleId,
    Guid CreatedBy,
    AssigneeMode AssigneeMode,
    Guid? ParentTaskId,
    string Title,
    string? Description,
    TaskStatus Status,
    TaskPriority Priority,
    DateTimeOffset? DueAt,
    bool IsAllDay,
    string? Rrule,
    IReadOnlyList<DateTimeOffset>? RecurrenceExdates,
    IReadOnlyList<Guid> Assignees,
    IReadOnlyList<Guid> CompletedAssigneeIds,
    IReadOnlyList<ReminderDto> Reminders,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? DeletedAt,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>Создание или обновление задачи; client_guid обеспечивает идемпотентность.</summary>
public sealed record TaskUpsertDto(
    Guid ClientGuid,
    AssigneeMode AssigneeMode,
    Guid? ParentTaskId,
    string Title,
    string? Description,
    TaskStatus Status,
    TaskPriority Priority,
    DateTimeOffset? DueAt,
    bool IsAllDay,
    string? Rrule,
    IReadOnlyList<DateTimeOffset>? RecurrenceExdates,
    IReadOnlyList<ReminderDto> Reminders,
    long? BaseVersion = null);

/// <summary>Обновление набора напоминаний задачи.</summary>
public sealed record ReminderUpdateDto(IReadOnlyList<ReminderDto> Reminders, long BaseVersion);

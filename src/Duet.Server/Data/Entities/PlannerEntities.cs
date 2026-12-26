using Duet.Shared.Contracts;
using TaskStatus = Duet.Shared.Contracts.TaskStatus;

namespace Duet.Server.Data.Entities;

/// <summary>Задача или подзадача (parent_task_id). RRULE и is_all_day в UTC-контексте.</summary>
public sealed class TaskItem
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid CreatedBy { get; set; }
    public AssigneeMode AssigneeMode { get; set; }
    public Guid? ParentTaskId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public TaskStatus Status { get; set; }
    public TaskPriority Priority { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public bool IsAllDay { get; set; }
    public string? Rrule { get; set; }
    public DateTimeOffset[]? RecurrenceExdates { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? ClientGuid { get; set; }
    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Исполнитель задачи; completed_at обязателен для закрытия joint-задачи.</summary>
public sealed class TaskAssignee
{
    public Guid TaskId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

/// <summary>Событие календаря без статуса выполнения (годовщина, свидание).</summary>
public sealed class EventItem
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid CreatedBy { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset? EndAt { get; set; }
    public bool IsAllDay { get; set; }
    public string? Location { get; set; }
    public string? Rrule { get; set; }
    public DateTimeOffset[]? RecurrenceExdates { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? ClientGuid { get; set; }
    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Напоминание с оффсетом в минутах; доставка — локальная нотификация на устройстве.</summary>
public sealed class Reminder
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid? TaskId { get; set; }
    public Guid? EventId { get; set; }
    public Guid UserId { get; set; }
    public int OffsetMinutes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

using Duet.Server.Data.Entities;
using Duet.Shared.Contracts;

namespace Duet.Server.Planner;

/// <summary>Преобразование сущностей планера в контракты Duet.Shared.</summary>
public static class PlannerMapping
{
    public static TaskDto ToDto(
        TaskItem task,
        IReadOnlyList<TaskAssignee> assignees,
        IReadOnlyList<Reminder> reminders) => new(
        task.Id,
        task.CoupleId,
        task.CreatedBy,
        task.AssigneeMode,
        task.ParentTaskId,
        task.Title,
        task.Description,
        task.Status,
        task.Priority,
        task.DueAt,
        task.IsAllDay,
        task.Rrule,
        task.RecurrenceExdates,
        assignees.Select(x => x.UserId).ToArray(),
        assignees.Where(x => x.CompletedAt is not null).Select(x => x.UserId).ToArray(),
        reminders.Select(x => new ReminderDto(x.Id, x.OffsetMinutes)).ToArray(),
        task.CompletedAt,
        task.DeletedAt,
        task.Version,
        task.CreatedAt,
        task.UpdatedAt);

    public static EventDto ToDto(EventItem e) => new(
        e.Id,
        e.CoupleId,
        e.CreatedBy,
        e.Title,
        e.Description,
        e.StartAt,
        e.EndAt,
        e.IsAllDay,
        e.Location,
        e.Rrule,
        e.RecurrenceExdates,
        e.DeletedAt,
        e.Version,
        e.CreatedAt,
        e.UpdatedAt);
}

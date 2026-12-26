using Duet.Server.Common;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Server.Domain;
using Duet.Server.Hubs;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using TaskStatus = Duet.Shared.Contracts.TaskStatus;

namespace Duet.Server.Planner;

/// <summary>Задачи: назначения self/partner/joint, подзадачи, напоминания, LWW, аудит и Signals.</summary>
public sealed class TaskService(
    DuetDbContext db,
    IHubContext<DuetHub> hub)
{
    public async Task<PagedResult<TaskDto>> ListAsync(
        Guid coupleId, string? cursor, int limit, TaskStatus? status, Guid? assigneeId, CancellationToken ct = default)
    {
        var query = db.Tasks.Where(x => x.CoupleId == coupleId && x.DeletedAt == null);
        if (status is not null) query = query.Where(x => x.Status == status.Value);
        if (assigneeId is not null)
            query = query.Where(x => db.TaskAssignees.Any(a => a.TaskId == x.Id && a.UserId == assigneeId.Value));

        if (CursorCodec.TryDecode(cursor, out var cTime, out var cId))
            query = query.Where(x => x.CreatedAt < cTime || (x.CreatedAt == cTime && x.Id.CompareTo(cId) < 0));

        var items = await query
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(limit + 1)
            .ToListAsync(ct);

        var hasMore = items.Count > limit;
        var page = hasMore ? items.Take(limit).ToList() : items;
        var ids = page.Select(x => x.Id).ToArray();

        var assignees = await db.TaskAssignees.Where(x => ids.Contains(x.TaskId)).ToListAsync(ct);
        var reminders = await db.Reminders.Where(x => x.TaskId != null && ids.Contains(x.TaskId.Value)).ToListAsync(ct);

        var dtos = page.Select(t => PlannerMapping.ToDto(t,
            assignees.Where(a => a.TaskId == t.Id).ToList(),
            reminders.Where(r => r.TaskId == t.Id).ToList())).ToList();

        var next = hasMore ? CursorCodec.Encode(page[^1].CreatedAt, page[^1].Id) : null;
        return new PagedResult<TaskDto>(dtos, next, hasMore);
    }

    public async Task<ServiceResult<TaskDto>> GetAsync(Guid coupleId, Guid id, CancellationToken ct = default)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        if (task is null) return ServiceResult<TaskDto>.Fail(ProblemCodes.NotFound, "Задача не найдена.");
        return ServiceResult<TaskDto>.Ok(await LoadDtoAsync(task, ct));
    }

    public async Task<ServiceResult<TaskDto>> CreateAsync(
        Guid coupleId, Guid actorId, TaskUpsertDto request, CancellationToken ct = default)
    {
        var existing = await db.Tasks.FirstOrDefaultAsync(x => x.CoupleId == coupleId && x.ClientGuid == request.ClientGuid, ct);
        if (existing is not null)
            return ServiceResult<TaskDto>.Ok(await LoadDtoAsync(existing, ct));

        var partnerId = await GetPartnerIdAsync(coupleId, actorId, ct);
        var validation = await Validate(request, partnerId, coupleId, ct);
        if (validation is not null) return ServiceResult<TaskDto>.Fail(ProblemCodes.ValidationFailed, validation);

        var now = DateTimeOffset.UtcNow;
        var task = new TaskItem
        {
            Id = Guid.NewGuid(),
            CoupleId = coupleId,
            CreatedBy = actorId,
            AssigneeMode = request.AssigneeMode,
            ParentTaskId = request.ParentTaskId,
            Title = request.Title.Trim(),
            Description = request.Description,
            Status = request.Status,
            Priority = request.Priority,
            DueAt = request.DueAt,
            IsAllDay = request.IsAllDay,
            Rrule = request.Rrule,
            RecurrenceExdates = request.RecurrenceExdates?.ToArray(),
            ClientGuid = request.ClientGuid,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Tasks.Add(task);
        foreach (var userId in ResolveAssignees(request.AssigneeMode, actorId, partnerId))
            db.TaskAssignees.Add(new TaskAssignee { TaskId = task.Id, UserId = userId });
        ReplaceReminders(coupleId, task.Id, actorId, request.Reminders, now);

        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Task, task.Id,
            SyncOperation.Upsert, task.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "task", task.Id, "created",
            new Dictionary<string, string> { ["mode"] = task.AssigneeMode.ToString(), ["status"] = task.Status.ToString() }, now, ct);

        var dto = await LoadDtoAsync(task, ct);
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(HubMethods.TaskChanged, dto, ct);
        return ServiceResult<TaskDto>.Ok(dto);
    }

    public async Task<ServiceResult<TaskDto>> UpdateAsync(
        Guid coupleId, Guid actorId, Guid id, TaskUpsertDto request, CancellationToken ct = default)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        if (task is null) return ServiceResult<TaskDto>.Fail(ProblemCodes.NotFound, "Задача не найдена.");
        if (request.BaseVersion is not null && request.BaseVersion != task.Version)
            return ServiceResult<TaskDto>.Fail(ProblemCodes.ConflictVersion,
                $"Версия устарела: ожидалась {request.BaseVersion}, актуальна {task.Version}.");

        var partnerId = await GetPartnerIdAsync(coupleId, actorId, ct);
        var validation = await Validate(request, partnerId, coupleId, ct, id);
        if (validation is not null) return ServiceResult<TaskDto>.Fail(ProblemCodes.ValidationFailed, validation);

        var now = DateTimeOffset.UtcNow;
        task.AssigneeMode = request.AssigneeMode;
        task.ParentTaskId = request.ParentTaskId;
        task.Title = request.Title.Trim();
        task.Description = request.Description;
        task.Status = request.Status;
        task.Priority = request.Priority;
        task.DueAt = request.DueAt;
        task.IsAllDay = request.IsAllDay;
        task.Rrule = request.Rrule;
        task.RecurrenceExdates = request.RecurrenceExdates?.ToArray();
        task.UpdatedAt = now;
        task.Version = LwwRules.NextVersion(task.Version);

        var desiredAssignees = ResolveAssignees(request.AssigneeMode, actorId, partnerId);
        var currentAssignees = await db.TaskAssignees.Where(x => x.TaskId == task.Id).ToListAsync(ct);
        foreach (var a in currentAssignees.Where(a => !desiredAssignees.Contains(a.UserId)))
            db.TaskAssignees.Remove(a);
        foreach (var userId in desiredAssignees.Where(u => currentAssignees.All(a => a.UserId != u)))
            db.TaskAssignees.Add(new TaskAssignee { TaskId = task.Id, UserId = userId });

        var currentReminders = await db.Reminders.Where(x => x.TaskId == task.Id).ToListAsync(ct);
        db.Reminders.RemoveRange(currentReminders);
        ReplaceReminders(coupleId, task.Id, actorId, request.Reminders, now);

        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Task, task.Id,
            SyncOperation.Upsert, task.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "task", task.Id, "updated",
            new Dictionary<string, string> { ["status"] = task.Status.ToString(), ["version"] = task.Version.ToString() }, now, ct);

        var dto = await LoadDtoAsync(task, ct);
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(HubMethods.TaskChanged, dto, ct);
        return ServiceResult<TaskDto>.Ok(dto);
    }

    /// <summary>Отмечает выполнение доли текущего участника; joint закрывается только при всех отметках.</summary>
    public async Task<ServiceResult<TaskDto>> CompleteAsync(Guid coupleId, Guid actorId, Guid id, CancellationToken ct = default)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        if (task is null || task.DeletedAt is not null)
            return ServiceResult<TaskDto>.Fail(ProblemCodes.NotFound, "Задача не найдена.");

        var assignees = await db.TaskAssignees.Where(x => x.TaskId == id).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var state = new TaskCompletionState(task.AssigneeMode,
            assignees.Select(x => x.UserId).ToArray(),
            assignees.Where(x => x.CompletedAt is not null).Select(x => x.UserId).ToArray(), now);

        if (!JointCompletionRules.CanComplete(actorId, state))
            return ServiceResult<TaskDto>.Fail(ProblemCodes.ValidationFailed, "Участник уже отметил задачу или не является исполнителем.");

        var mine = assignees.First(x => x.UserId == actorId);
        mine.CompletedAt = now;
        var updatedState = state with { CompletedAssigneeIds = state.CompletedAssigneeIds.Append(actorId).ToArray() };
        task.Status = JointCompletionRules.ResolveStatus(updatedState);
        task.CompletedAt = JointCompletionRules.ResolveCompletedAt(updatedState, now);
        task.UpdatedAt = now;
        task.Version = LwwRules.NextVersion(task.Version);

        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Task, task.Id,
            SyncOperation.Upsert, task.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "task", task.Id,
            task.Status == TaskStatus.Done ? "completed" : "joint_part_completed",
            new Dictionary<string, string> { ["status"] = task.Status.ToString() }, now, ct);

        var dto = await LoadDtoAsync(task, ct);
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(HubMethods.TaskChanged, dto, ct);
        return ServiceResult<TaskDto>.Ok(dto);
    }

    public async Task<ServiceResult<TaskDto>> ReopenAsync(Guid coupleId, Guid actorId, Guid id, CancellationToken ct = default)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        if (task is null) return ServiceResult<TaskDto>.Fail(ProblemCodes.NotFound, "Задача не найдена.");
        var now = DateTimeOffset.UtcNow;
        // Сначала открываем задачу, затем снимаем отметки исполнителей:
        // триггеры запрещают снимать completed_at у исполнителей закрытой задачи
        // и закрывать задачу с неотмеченными исполнителями.
        task.Status = TaskStatus.InProgress;
        task.CompletedAt = null;
        task.UpdatedAt = now;
        task.Version = LwwRules.NextVersion(task.Version);
        await db.SaveChangesAsync(ct);
        var assignees = await db.TaskAssignees.Where(x => x.TaskId == id).ToListAsync(ct);
        foreach (var a in assignees) a.CompletedAt = null;

        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Task, task.Id,
            SyncOperation.Upsert, task.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "task", task.Id, "reopened", null, now, ct);

        var dto = await LoadDtoAsync(task, ct);
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(HubMethods.TaskChanged, dto, ct);
        return ServiceResult<TaskDto>.Ok(dto);
    }

    public async Task<ServiceResult<TaskDto>> DeleteAsync(Guid coupleId, Guid actorId, Guid id, CancellationToken ct = default)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        if (task is null) return ServiceResult<TaskDto>.Fail(ProblemCodes.NotFound, "Задача не найдена.");
        var now = DateTimeOffset.UtcNow;
        task.DeletedAt = now;
        task.UpdatedAt = now;
        task.Version = LwwRules.NextVersion(task.Version);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Task, task.Id,
            SyncOperation.Delete, task.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "task", task.Id, "deleted", null, now, ct);
        return ServiceResult<TaskDto>.Ok(await LoadDtoAsync(task, ct));
    }

    private async Task<TaskDto> LoadDtoAsync(TaskItem task, CancellationToken ct)
    {
        var assignees = await db.TaskAssignees.Where(x => x.TaskId == task.Id).ToListAsync(ct);
        var reminders = await db.Reminders.Where(x => x.TaskId == task.Id).ToListAsync(ct);
        return PlannerMapping.ToDto(task, assignees, reminders);
    }

    private async Task<Guid> GetPartnerIdAsync(Guid coupleId, Guid actorId, CancellationToken ct)
    {
        var members = await db.CoupleMembers
            .Where(x => x.CoupleId == coupleId)
            .Select(x => x.UserId)
            .ToListAsync(ct);
        return members.FirstOrDefault(x => x != actorId);
    }

    private static Guid[] ResolveAssignees(AssigneeMode mode, Guid actorId, Guid partnerId) => mode switch
    {
        AssigneeMode.Self => [actorId],
        AssigneeMode.Partner => partnerId == Guid.Empty ? [] : [partnerId],
        AssigneeMode.Joint => partnerId == Guid.Empty ? [actorId] : [actorId, partnerId],
        _ => []
    };

    private async Task<string?> Validate(TaskUpsertDto request, Guid partnerId, Guid coupleId, CancellationToken ct, Guid? currentId = null)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 512)
            return "Название задачи обязательно и не длиннее 512 символов.";
        if (request.DueAt is not null && request.DueAt.Value.Offset != TimeSpan.Zero)
            return "due_at должен передаваться в UTC.";
        if (request.AssigneeMode == AssigneeMode.Partner && partnerId == Guid.Empty)
            return "В паре пока нет второго участника.";
        if (request.ParentTaskId is not null)
        {
            if (request.ParentTaskId == currentId)
                return "Задача не может быть собственной подзадачей.";
            var parent = await db.Tasks.FirstOrDefaultAsync(x => x.Id == request.ParentTaskId && x.CoupleId == coupleId, ct);
            if (parent is null || parent.ParentTaskId is not null)
                return "Родительская задача не найдена или уже является подзадачей.";
        }
        if (request.Reminders.Any(r => r.OffsetMinutes < -525600 || r.OffsetMinutes > 525600))
            return "Некорректный оффсет напоминания.";
        return null;
    }

    private void ReplaceReminders(Guid coupleId, Guid taskId, Guid userId, IReadOnlyList<ReminderDto> reminders, DateTimeOffset now)
    {
        foreach (var r in reminders)
        {
            db.Reminders.Add(new Reminder
            {
                Id = Guid.NewGuid(),
                CoupleId = coupleId,
                TaskId = taskId,
                UserId = userId,
                OffsetMinutes = r.OffsetMinutes,
                CreatedAt = now,
                UpdatedAt = now
            });
        }
    }
}

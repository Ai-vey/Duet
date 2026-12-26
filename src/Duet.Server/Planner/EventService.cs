using Duet.Server.Common;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Server.Domain;
using Duet.Server.Hubs;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Duet.Server.Planner;

/// <summary>События календаря (годовщины/свидания) без статуса выполнения.</summary>
public sealed class EventService(DuetDbContext db, IHubContext<DuetHub> hub)
{
    public async Task<PagedResult<EventDto>> ListAsync(Guid coupleId, string? cursor, int limit, CancellationToken ct = default)
    {
        var query = db.Events.Where(x => x.CoupleId == coupleId && x.DeletedAt == null);
        if (CursorCodec.TryDecode(cursor, out var cTime, out var cId))
            query = query.Where(x => x.CreatedAt < cTime || (x.CreatedAt == cTime && x.Id.CompareTo(cId) < 0));

        var items = await query
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(limit + 1)
            .ToListAsync(ct);

        var hasMore = items.Count > limit;
        var page = hasMore ? items.Take(limit).ToList() : items;
        var next = hasMore ? CursorCodec.Encode(page[^1].CreatedAt, page[^1].Id) : null;
        return new PagedResult<EventDto>(page.Select(PlannerMapping.ToDto).ToList(), next, hasMore);
    }

    public async Task<ServiceResult<EventDto>> GetAsync(Guid coupleId, Guid id, CancellationToken ct = default)
    {
        var entity = await db.Events.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        return entity is null
            ? ServiceResult<EventDto>.Fail(ProblemCodes.NotFound, "Событие не найдено.")
            : ServiceResult<EventDto>.Ok(PlannerMapping.ToDto(entity));
    }

    public async Task<ServiceResult<EventDto>> CreateAsync(Guid coupleId, Guid actorId, EventUpsertDto request, CancellationToken ct = default)
    {
        var existing = await db.Events.FirstOrDefaultAsync(x => x.CoupleId == coupleId && x.ClientGuid == request.ClientGuid, ct);
        if (existing is not null) return ServiceResult<EventDto>.Ok(PlannerMapping.ToDto(existing));

        var validation = Validate(request);
        if (validation is not null) return ServiceResult<EventDto>.Fail(ProblemCodes.ValidationFailed, validation);

        var now = DateTimeOffset.UtcNow;
        var entity = new EventItem
        {
            Id = Guid.NewGuid(),
            CoupleId = coupleId,
            CreatedBy = actorId,
            Title = request.Title.Trim(),
            Description = request.Description,
            StartAt = request.StartAt,
            EndAt = request.EndAt,
            IsAllDay = request.IsAllDay,
            Location = request.Location,
            Rrule = request.Rrule,
            RecurrenceExdates = request.RecurrenceExdates?.ToArray(),
            ClientGuid = request.ClientGuid,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Events.Add(entity);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Event, entity.Id,
            SyncOperation.Upsert, entity.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "event", entity.Id, "created", null, now, ct);

        var dto = PlannerMapping.ToDto(entity);
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(HubMethods.EventChanged, dto, ct);
        await DuetHub.NotifyPartnerAsync(hub, coupleId, NotificationKinds.Event, actorId, ct);
        return ServiceResult<EventDto>.Ok(dto);
    }

    public async Task<ServiceResult<EventDto>> UpdateAsync(
        Guid coupleId, Guid actorId, Guid id, EventUpsertDto request, CancellationToken ct = default)
    {
        var entity = await db.Events.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        if (entity is null) return ServiceResult<EventDto>.Fail(ProblemCodes.NotFound, "Событие не найдено.");
        if (request.BaseVersion is not null && request.BaseVersion != entity.Version)
            return ServiceResult<EventDto>.Fail(ProblemCodes.ConflictVersion,
                $"Версия устарела: ожидалась {request.BaseVersion}, актуальна {entity.Version}.");

        var validation = Validate(request);
        if (validation is not null) return ServiceResult<EventDto>.Fail(ProblemCodes.ValidationFailed, validation);

        var now = DateTimeOffset.UtcNow;
        entity.Title = request.Title.Trim();
        entity.Description = request.Description;
        entity.StartAt = request.StartAt;
        entity.EndAt = request.EndAt;
        entity.IsAllDay = request.IsAllDay;
        entity.Location = request.Location;
        entity.Rrule = request.Rrule;
        entity.RecurrenceExdates = request.RecurrenceExdates?.ToArray();
        entity.UpdatedAt = now;
        entity.Version = LwwRules.NextVersion(entity.Version);

        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Event, entity.Id,
            SyncOperation.Upsert, entity.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "event", entity.Id, "updated",
            new Dictionary<string, string> { ["version"] = entity.Version.ToString() }, now, ct);

        var dto = PlannerMapping.ToDto(entity);
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(HubMethods.EventChanged, dto, ct);
        return ServiceResult<EventDto>.Ok(dto);
    }

    public async Task<ServiceResult<EventDto>> DeleteAsync(Guid coupleId, Guid actorId, Guid id, CancellationToken ct = default)
    {
        var entity = await db.Events.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        if (entity is null) return ServiceResult<EventDto>.Fail(ProblemCodes.NotFound, "Событие не найдено.");
        var now = DateTimeOffset.UtcNow;
        entity.DeletedAt = now;
        entity.UpdatedAt = now;
        entity.Version = LwwRules.NextVersion(entity.Version);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Event, entity.Id,
            SyncOperation.Delete, entity.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "event", entity.Id, "deleted", null, now, ct);
        return ServiceResult<EventDto>.Ok(PlannerMapping.ToDto(entity));
    }

    private static string? Validate(EventUpsertDto request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 512)
            return "Название события обязательно и не длиннее 512 символов.";
        if (request.StartAt.Offset != TimeSpan.Zero)
            return "start_at должен передаваться в UTC.";
        if (request.EndAt is not null)
        {
            if (request.EndAt.Value.Offset != TimeSpan.Zero) return "end_at должен передаваться в UTC.";
            if (request.EndAt <= request.StartAt) return "end_at должен быть позже start_at.";
        }
        return null;
    }
}

using System.Security.Claims;
using Duet.Server.Common;
using Duet.Server.Data;
using Duet.Server.Planner;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Duet.Server.Endpoints;

public static class SyncEndpoints
{
    /// <summary>Дельта-синхронизация на основе монотонного change_log.id (курсор).</summary>
    public static IEndpointRouteBuilder MapSyncEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(ApiRoutes.Sync.Delta, async (
            ClaimsPrincipal principal, DuetDbContext db, string? since, int limit = 100, CancellationToken ct = default) =>
        {
            var coupleId = principal.CoupleId();
            var after = 0L;
            if (!string.IsNullOrWhiteSpace(since) && !long.TryParse(since, out after))
                return ProblemHelper.ValidationFail(new Dictionary<string, string[]>
                    { ["since"] = ["Некорректный курсор синхронизации."] });

            var rows = await db.ChangeLog
                .Where(x => x.CoupleId == coupleId && x.Id > after)
                .OrderBy(x => x.Id)
                .Take(Math.Clamp(limit, 1, 200) + 1)
                .ToListAsync(ct);

            var hasMore = rows.Count > limit;
            var page = hasMore ? rows.Take(limit).ToList() : rows;
            var changes = new List<SyncChange>(page.Count);

            foreach (var row in page)
            {
                object? payload = null;
                var op = Enum.Parse<SyncOperation>(row.Op, true);
                if (Enum.TryParse<SyncEntityType>(row.EntityType, true, out var entityType))
                {
                    payload = entityType switch
                    {
                        SyncEntityType.Task when op == SyncOperation.Upsert =>
                            await LoadTaskAsync(db, row.EntityId, ct),
                        SyncEntityType.Event when op == SyncOperation.Upsert =>
                            await LoadEventAsync(db, row.EntityId, ct),
                        _ => null
                    };
                }
                changes.Add(new SyncChange(entityType, row.EntityId, op, row.Version, payload));
            }

            var cursor = (page.Count > 0 ? page[^1].Id : after).ToString();
            return Results.Ok(new SyncEnvelope(cursor, hasMore, changes));
        }).WithTags("Sync").RequireAuthorization();

        return app;
    }

    private static async Task<TaskDto?> LoadTaskAsync(DuetDbContext db, Guid id, CancellationToken ct)
    {
        var task = await db.Tasks.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (task is null) return null;
        var assignees = await db.TaskAssignees.Where(x => x.TaskId == id).ToListAsync(ct);
        var reminders = await db.Reminders.Where(x => x.TaskId == id).ToListAsync(ct);
        return PlannerMapping.ToDto(task, assignees, reminders);
    }

    private static async Task<EventDto?> LoadEventAsync(DuetDbContext db, Guid id, CancellationToken ct)
    {
        var entity = await db.Events.FirstOrDefaultAsync(x => x.Id == id, ct);
        return entity is null ? null : PlannerMapping.ToDto(entity);
    }
}

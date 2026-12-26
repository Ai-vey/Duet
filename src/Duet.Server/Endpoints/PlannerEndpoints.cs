using System.Security.Claims;
using Duet.Server.Common;
using Duet.Server.Planner;
using Duet.Shared.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using TaskStatus = Duet.Shared.Contracts.TaskStatus;

namespace Duet.Server.Endpoints;

public static class PlannerEndpoints
{
    public static IEndpointRouteBuilder MapPlannerEndpoints(this IEndpointRouteBuilder app)
    {
        var tasks = app.MapGroup(ApiRoutes.Tasks.Root).WithTags("Tasks").RequireAuthorization();

        tasks.MapGet("", async (
            ClaimsPrincipal principal, TaskService service, string? cursor, int limit = 50,
            TaskStatus? status = null, Guid? assignee = null, CancellationToken ct = default) =>
            Results.Ok(await service.ListAsync(principal.CoupleId(), cursor,
                Math.Clamp(limit, 1, 200), status, assignee, ct)));

        tasks.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal principal, TaskService service, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.GetAsync(principal.CoupleId(), id, ct);
            return result.IsValid ? Results.Ok(result.Value) : ProblemHelper.NotFound(result.Detail ?? "Сущность не найдена.", http);
        });

        tasks.MapPost("", async (
            TaskUpsertDto request, ClaimsPrincipal principal, TaskService service,
            TaskUpsertValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            var result = await service.CreateAsync(principal.CoupleId(), principal.UserId(), request, ct);
            return result.IsValid
                ? Results.Created($"{ApiRoutes.Tasks.Root}/{result.Value!.Id}", result.Value)
                : ProblemHelper.Fail(StatusCodes.Status400BadRequest, result.ErrorCode!, result.Detail!, http);
        });

        tasks.MapPatch("/{id:guid}", async (
            Guid id, TaskUpsertDto request, ClaimsPrincipal principal, TaskService service,
            TaskUpsertValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            var result = await service.UpdateAsync(principal.CoupleId(), principal.UserId(), id, request, ct);
            return MapResult(result, http);
        });

        tasks.MapPost("/{id:guid}/complete", async (
            Guid id, ClaimsPrincipal principal, TaskService service, HttpContext http, CancellationToken ct) =>
            MapResult(await service.CompleteAsync(principal.CoupleId(), principal.UserId(), id, ct), http));

        tasks.MapPost("/{id:guid}/reopen", async (
            Guid id, ClaimsPrincipal principal, TaskService service, HttpContext http, CancellationToken ct) =>
            MapResult(await service.ReopenAsync(principal.CoupleId(), principal.UserId(), id, ct), http));

        tasks.MapDelete("/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, TaskService service, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(principal.CoupleId(), principal.UserId(), id, ct);
            return result.IsValid ? Results.NoContent() : ProblemHelper.NotFound(result.Detail ?? "Сущность не найдена.", http);
        });

        tasks.MapPatch("/{id:guid}/reminders", async (
            Guid id, ReminderUpdateDto request, ClaimsPrincipal principal, TaskService service,
            HttpContext http, CancellationToken ct) =>
        {
            var existing = await service.GetAsync(principal.CoupleId(), id, ct);
            if (!existing.IsValid) return ProblemHelper.NotFound(existing.Detail ?? "Задача не найдена.", http);
            var current = existing.Value!;
            var updated = await service.UpdateAsync(principal.CoupleId(), principal.UserId(), id,
                new TaskUpsertDto(
                    Guid.NewGuid(),
                    current.AssigneeMode,
                    current.ParentTaskId,
                    current.Title,
                    current.Description,
                    current.Status,
                    current.Priority,
                    current.DueAt,
                    current.IsAllDay,
                    current.Rrule,
                    current.RecurrenceExdates,
                    request.Reminders,
                    request.BaseVersion), ct);
            return MapResult(updated, http);
        });

        var events = app.MapGroup(ApiRoutes.Events.Root).WithTags("Events").RequireAuthorization();

        events.MapGet("", async (
            ClaimsPrincipal principal, EventService service, string? cursor, int limit = 50, CancellationToken ct = default) =>
            Results.Ok(await service.ListAsync(principal.CoupleId(), cursor, Math.Clamp(limit, 1, 200), ct)));

        events.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal principal, EventService service, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.GetAsync(principal.CoupleId(), id, ct);
            return result.IsValid ? Results.Ok(result.Value) : ProblemHelper.NotFound(result.Detail ?? "Сущность не найдена.", http);
        });

        events.MapPost("", async (
            EventUpsertDto request, ClaimsPrincipal principal, EventService service,
            EventUpsertValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            var result = await service.CreateAsync(principal.CoupleId(), principal.UserId(), request, ct);
            return result.IsValid
                ? Results.Created($"{ApiRoutes.Events.Root}/{result.Value!.Id}", result.Value)
                : ProblemHelper.Fail(StatusCodes.Status400BadRequest, result.ErrorCode!, result.Detail!, http);
        });

        events.MapPatch("/{id:guid}", async (
            Guid id, EventUpsertDto request, ClaimsPrincipal principal, EventService service,
            EventUpsertValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            var result = await service.UpdateAsync(principal.CoupleId(), principal.UserId(), id, request, ct);
            return MapResult(result, http);
        });

        events.MapDelete("/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, EventService service, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.DeleteAsync(principal.CoupleId(), principal.UserId(), id, ct);
            return result.IsValid ? Results.NoContent() : ProblemHelper.NotFound(result.Detail ?? "Сущность не найдена.", http);
        });

        return app;
    }

    private static IResult MapResult<T>(ServiceResult<T> result, HttpContext http) =>
        result.IsValid
            ? Results.Ok(result.Value)
            : result.ErrorCode == ProblemCodes.ConflictVersion
                ? ProblemHelper.Conflict(result.ErrorCode!, result.Detail!, http)
                : ProblemHelper.Fail(StatusCodes.Status400BadRequest, result.ErrorCode!, result.Detail!, http);
}

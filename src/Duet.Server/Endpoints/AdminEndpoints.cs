using System.Security.Claims;
using Duet.Server.Admin;
using Duet.Server.Common;
using Duet.Server.Endpoints;
using Duet.Shared.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;

namespace Duet.Server.Endpoints;

/// <summary>Админ API: только role=owner, только метаданные (без тел сообщений и данных цикла).</summary>
public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup(ApiRoutes.V1 + "/admin")
            .WithTags("Admin")
            .RequireAuthorization("owner");

        admin.MapGet("/dashboard", async (AdminService service, CancellationToken ct) =>
            Results.Ok(await service.DashboardAsync(ct)));

        admin.MapGet("/users", async (AdminService service, CancellationToken ct) =>
            Results.Ok(await service.UsersAsync(ct)));

        admin.MapGet("/sessions", async (AdminService service, CancellationToken ct) =>
            Results.Ok(await service.SessionsAsync(ct)));

        admin.MapDelete("/sessions/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, AdminService service, HttpContext http, CancellationToken ct) =>
            await service.RevokeSessionAsync(id, principal.UserId(), ct)
                ? Results.NoContent()
                : ProblemHelper.NotFound("Сессия не найдена или уже отозвана.", http));

        admin.MapGet("/quotas", async (AdminService service, CancellationToken ct) =>
            Results.Ok(await service.QuotasAsync(ct)));

        admin.MapPut("/quotas/{coupleId:guid}", async (
            Guid coupleId, AdminQuotaUpdateDto request, ClaimsPrincipal principal,
            AdminService service, AdminQuotaUpdateValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            return await service.UpdateQuotaAsync(coupleId, request, principal.UserId(), ct)
                ? Results.NoContent()
                : ProblemHelper.NotFound("Пара не найдена.", http);
        });

        admin.MapGet("/storage", async (AdminService service, int skip = 0, int limit = 50, CancellationToken ct = default) =>
            Results.Ok(await service.StorageAsync(skip, limit, ct)));

        admin.MapPost("/backups/now", async (AdminService service, CancellationToken ct) =>
        {
            var file = await service.BackupNowAsync(ct);
            return file is null
                ? Results.Problem("Не удалось создать бэкап.", statusCode: StatusCodes.Status500InternalServerError)
                : Results.Ok(new { file });
        });

        admin.MapGet("/backups/schedule", async (AdminService service, CancellationToken ct) =>
        {
            var (enabled, hourUtc) = await service.GetBackupScheduleAsync(ct);
            return Results.Ok(new { enabled, hourUtc });
        });

        admin.MapPut("/backups/schedule", async (
            AdminBackupScheduleDto request, AdminService service,
            AdminBackupScheduleValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            await service.SetBackupScheduleAsync(request, ct);
            return Results.NoContent();
        });

        admin.MapGet("/logs", async (AdminService service, long after = 0, int limit = 100, CancellationToken ct = default) =>
            Results.Ok(await service.LogsAsync(after, limit, ct)));

        admin.MapPost("/broadcast-push", async (
            AdminBroadcastPushRequest request, AdminService service,
            AdminBroadcastPushValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            await service.BroadcastPushAsync(request, ct);
            return Results.NoContent();
        });

        admin.MapPost("/users/{id:guid}/reset-password", async (
            Guid id, ClaimsPrincipal principal, AdminService service, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.ResetPasswordAsync(id, principal.UserId(), ct);
            return result is null
                ? ProblemHelper.NotFound("Пользователь не найден.", http)
                : Results.Ok(result);
        });

        return app;
    }
}

using System.Security.Claims;
using Duet.Server.Common;
using Duet.Server.Cycle;
using Duet.Shared.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;

namespace Duet.Server.Endpoints;

public static class CycleEndpoints
{
    public static IEndpointRouteBuilder MapCycleEndpoints(this IEndpointRouteBuilder app)
    {
        var profile = app.MapGroup(ApiRoutes.Cycle.Profile).WithTags("Cycle").RequireAuthorization();
        profile.MapGet("", async (
            ClaimsPrincipal principal, CycleService service, HttpContext http, CancellationToken ct) =>
            MapResult(await service.GetProfileAsync(principal.UserId(), ct), http));
        profile.MapPost("", async (
            ClaimsPrincipal principal, CycleProfileUpsertDto request, CycleService service,
            CycleProfileUpsertValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            return MapResult(await service.UpsertProfileAsync(principal.UserId(), request, ct), http);
        });

        var entries = app.MapGroup(ApiRoutes.Cycle.Entries).WithTags("Cycle").RequireAuthorization();
        entries.MapGet("", async (
            ClaimsPrincipal principal, CycleService service, string? cursor, int limit = 50, CancellationToken ct = default) =>
            Results.Ok(await service.ListEntriesAsync(principal.UserId(), cursor, limit, ct)));
        entries.MapPost("", async (
            ClaimsPrincipal principal, CycleEntryUpsertDto request, CycleService service,
            CycleEntryUpsertValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            return MapResult(await service.UpsertEntryAsync(principal.UserId(), request, ct), http);
        });
        entries.MapDelete("/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, CycleService service, HttpContext http, CancellationToken ct) =>
            MapResult(await service.DeleteEntryAsync(principal.UserId(), id, ct), http));

        var share = app.MapGroup(ApiRoutes.Cycle.Share).WithTags("Cycle").RequireAuthorization();
        share.MapGet("", async (
            ClaimsPrincipal principal, CycleService service, HttpContext http, CancellationToken ct) =>
            MapResult(await service.GetShareAsync(principal.CoupleId(), principal.UserId(), ct), http));
        share.MapPut("", async (
            ClaimsPrincipal principal, CycleShareUpsertDto request, CycleService service,
            CycleShareUpsertValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            return MapResult(await service.UpsertShareAsync(principal.CoupleId(), principal.UserId(), request, ct), http);
        });

        return app;
    }

    private static IResult MapResult<T>(ServiceResult<T> result, HttpContext? http) =>
        result.IsValid ? Results.Ok(result.Value) : ChatEndpoints.MapError(result.ErrorCode!, result.Detail!, http!);
}

using System.Security.Claims;
using Duet.Server.Common;
using Duet.Server.PairFeatures;
using Duet.Shared.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;

namespace Duet.Server.Endpoints;

/// <summary>Маршруты парных фич Ф7 (v1.1): списки, годовщины, стрики, объятия, дайджест, капсула.</summary>
public static class CoupleFeaturesEndpoints
{
    public static IEndpointRouteBuilder MapCoupleFeaturesEndpoints(this IEndpointRouteBuilder app)
    {
        var lists = app.MapGroup(ApiRoutes.Lists.Root).WithTags("Couple Lists").RequireAuthorization();
        lists.MapGet("", async (ClaimsPrincipal p, CoupleFeaturesService s, CancellationToken ct) =>
            Results.Ok(await s.ListListsAsync(p.CoupleId(), ct)));

        lists.MapGet("/{id:guid}/items", async (Guid id, ClaimsPrincipal p, CoupleFeaturesService s, CancellationToken ct) =>
            Results.Ok(await s.ListItemsAsync(p.CoupleId(), id, ct)));

        lists.MapPost("", async (
            SharedListUpsertDto req, ClaimsPrincipal p, CoupleFeaturesService s,
            SharedListUpsertValidator v, HttpContext http, CancellationToken ct) =>
        {
            var check = await v.ValidateAsync(req, ct);
            if (!check.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(check), http);
            return Map(await s.CreateListAsync(p.CoupleId(), p.UserId(), req, ct), http,
                x => Results.Created($"{ApiRoutes.Lists.Root}/{x.Id}", x));
        });

        lists.MapPatch("/{id:guid}", async (
            Guid id, SharedListUpsertDto req, ClaimsPrincipal p, CoupleFeaturesService s,
            SharedListUpsertValidator v, HttpContext http, CancellationToken ct) =>
        {
            var check = await v.ValidateAsync(req, ct);
            if (!check.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(check), http);
            return Map(await s.UpdateListAsync(p.CoupleId(), p.UserId(), id, req, ct), http, Results.Ok);
        });

        lists.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal p, CoupleFeaturesService s, HttpContext http, CancellationToken ct) =>
            Map(await s.DeleteListAsync(p.CoupleId(), p.UserId(), id, ct), http, Results.Ok));

        lists.MapPost("/{id:guid}/items", async (
            Guid id, SharedListItemCreateDto req, ClaimsPrincipal p, CoupleFeaturesService s,
            SharedListItemCreateValidator v, HttpContext http, CancellationToken ct) =>
        {
            var check = await v.ValidateAsync(req, ct);
            if (!check.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(check), http);
            return Map(await s.AddItemAsync(p.CoupleId(), p.UserId(), id, req, ct), http,
                x => Results.Created($"{ApiRoutes.Lists.Root}/{id}/items", x));
        });

        lists.MapPatch("/{id:guid}/items/{itemId:guid}", async (
            Guid id, Guid itemId, SharedListItemUpdateDto req, ClaimsPrincipal p, CoupleFeaturesService s,
            SharedListItemUpdateValidator v, HttpContext http, CancellationToken ct) =>
        {
            var check = await v.ValidateAsync(req, ct);
            if (!check.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(check), http);
            return Map(await s.UpdateItemAsync(p.CoupleId(), p.UserId(), id, itemId, req, ct), http, Results.Ok);
        });

        lists.MapDelete("/{id:guid}/items/{itemId:guid}", async (
            Guid id, Guid itemId, ClaimsPrincipal p, CoupleFeaturesService s, HttpContext http, CancellationToken ct) =>
            Map(await s.DeleteItemAsync(p.CoupleId(), p.UserId(), id, itemId, ct), http, Results.Ok));

        app.MapGet(ApiRoutes.Anniversaries.Countdown, async (ClaimsPrincipal p, CoupleFeaturesService s, CancellationToken ct) =>
            Results.Ok(await s.GetCountdownAsync(p.CoupleId(), ct)))
            .WithTags("Anniversaries").RequireAuthorization();

        var hugs = app.MapGroup(ApiRoutes.Hugs.Root).WithTags("Hugs").RequireAuthorization();
        hugs.MapGet("/stats", async (ClaimsPrincipal p, CoupleFeaturesService s, CancellationToken ct) =>
            Results.Ok(await s.GetHugStatsAsync(p.CoupleId(), p.UserId(), ct)));
        hugs.MapPost("", async (
            HugCreateDto req, ClaimsPrincipal p, CoupleFeaturesService s,
            HugCreateValidator v, HttpContext http, CancellationToken ct) =>
        {
            var check = await v.ValidateAsync(req, ct);
            if (!check.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(check), http);
            return Map(await s.SendHugAsync(p.CoupleId(), p.UserId(), req, ct), http,
                x => Results.Created(ApiRoutes.Hugs.Root, x));
        });

        app.MapGet(ApiRoutes.Streaks.Root, async (ClaimsPrincipal p, CoupleFeaturesService s, CancellationToken ct) =>
            Results.Ok(await s.GetStreaksAsync(p.CoupleId(), ct)))
            .WithTags("Streaks").RequireAuthorization();

        var digest = app.MapGroup("/api/v1/digest").WithTags("Digest").RequireAuthorization();
        digest.MapGet("/current", async (ClaimsPrincipal p, CoupleFeaturesService s, CancellationToken ct) =>
            Results.Ok(await s.GetCurrentDigestAsync(p.CoupleId(), ct)));
        digest.MapGet("/history", async (ClaimsPrincipal p, CoupleFeaturesService s, CancellationToken ct) =>
            Results.Ok(await s.GetDigestHistoryAsync(p.CoupleId(), ct)));

        var capsules = app.MapGroup(ApiRoutes.Capsules.Root).WithTags("Year Capsule").RequireAuthorization();
        capsules.MapGet("", async (ClaimsPrincipal p, CoupleFeaturesService s, CancellationToken ct) =>
            Results.Ok(await s.ListCapsulesAsync(p.CoupleId(), ct)));
        capsules.MapPost("", async (
            YearCapsuleCreateDto req, ClaimsPrincipal p, CoupleFeaturesService s,
            YearCapsuleCreateValidator v, HttpContext http, CancellationToken ct) =>
        {
            var check = await v.ValidateAsync(req, ct);
            if (!check.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(check), http);
            return Map(await s.CreateCapsuleAsync(p.CoupleId(), p.UserId(), req, ct), http,
                x => Results.Created($"{ApiRoutes.Capsules.Root}/{x.Id}", x));
        });
        capsules.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal p, CoupleFeaturesService s, HttpContext http, CancellationToken ct) =>
            Map(await s.GetCapsuleAsync(p.CoupleId(), id, ct), http, Results.Ok));
        capsules.MapPost("/{id:guid}/purge-hot", async (
            Guid id, CapsulePurgeRequestDto req, ClaimsPrincipal p, CoupleFeaturesService s,
            HttpContext http, CancellationToken ct) =>
            Map(await s.PurgeHotAsync(p.CoupleId(), p.UserId(), id, req.Confirm, ct), http, Results.Ok));

        return app;
    }

    private static IResult Map<T>(
        ServiceResult<T> result, HttpContext http, Func<T, IResult> onSuccess) =>
        result.IsValid
            ? onSuccess(result.Value!)
            : result.ErrorCode == ProblemCodes.NotFound
                ? ProblemHelper.NotFound(result.Detail ?? "Сущность не найдена.", http)
                : result.ErrorCode == ProblemCodes.ConflictVersion
                    ? ProblemHelper.Conflict(result.ErrorCode, result.Detail!, http)
                    : ProblemHelper.Fail(StatusCodes.Status400BadRequest, result.ErrorCode!, result.Detail!, http);
}

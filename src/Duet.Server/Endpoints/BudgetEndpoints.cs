using System.Security.Claims;
using Duet.Server.Common;
using Duet.Server.PairFeatures;
using Duet.Shared.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;

namespace Duet.Server.Endpoints;

/// <summary>Журнал трат пары в рублях и месячная статистика.</summary>
public static class BudgetEndpoints
{
    public static IEndpointRouteBuilder MapBudgetEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRoutes.Budget.Root).WithTags("Budget").RequireAuthorization();

        group.MapGet("", async (
            ClaimsPrincipal p, BudgetService s, int? year, int? month, CancellationToken ct) =>
            Results.Ok(await s.ListAsync(p.CoupleId(), year, month, ct)));

        group.MapGet("/summary", async (
            ClaimsPrincipal p, BudgetService s, int? year, int? month, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            return Results.Ok(await s.SummaryAsync(
                p.CoupleId(), year ?? now.Year, month ?? now.Month, ct));
        });

        group.MapPost("", async (
            ExpenseCreateDto req, ClaimsPrincipal p, BudgetService s,
            ExpenseCreateValidator v, HttpContext http, CancellationToken ct) =>
        {
            var check = await v.ValidateAsync(req, ct);
            if (!check.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(check), http);
            return Map(await s.CreateAsync(p.CoupleId(), p.UserId(), req, ct), http,
                x => Results.Created($"{ApiRoutes.Budget.Root}/{x.Id}", x));
        });

        group.MapDelete("/{id:guid}", async (
            Guid id, ClaimsPrincipal p, BudgetService s, HttpContext http, CancellationToken ct) =>
            Map(await s.DeleteAsync(p.CoupleId(), id, ct), http, Results.Ok));

        return app;
    }

    private static IResult Map<T>(
        ServiceResult<T> result, HttpContext http, Func<T, IResult> onSuccess) =>
        result.IsValid
            ? onSuccess(result.Value!)
            : result.ErrorCode == ProblemCodes.NotFound
                ? ProblemHelper.NotFound(result.Detail ?? "Сущность не найдена.", http)
                : ProblemHelper.Fail(StatusCodes.Status400BadRequest, result.ErrorCode!, result.Detail!, http);
}

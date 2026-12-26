using System.Security.Claims;
using Duet.Server.Common;
using Duet.Server.Pairing;
using Duet.Shared.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;

namespace Duet.Server.Endpoints;

public static class PairingEndpoints
{
    public static IEndpointRouteBuilder MapPairingEndpoints(this IEndpointRouteBuilder app)
    {
        var invites = app.MapGroup(ApiRoutes.V1 + "/invites").WithTags("Pairing").RequireAuthorization();

        invites.MapPost("", async (ClaimsPrincipal principal, InviteService service, HttpContext http, CancellationToken ct) =>
        {
            var result = await service.CreateAsync(principal.UserId(), ct);
            return result.IsValid
                ? Results.Ok(result.Created)
                : ProblemHelper.Forbidden(result.Detail!, http);
        });

        invites.MapGet("", async (ClaimsPrincipal principal, InviteService service, CancellationToken ct) =>
            Results.Ok(await service.ListAsync(principal.UserId(), ct)));

        invites.MapDelete("/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, InviteService service, HttpContext http, CancellationToken ct) =>
            await service.RevokeAsync(principal.UserId(), id, ct)
                ? Results.NoContent()
                : ProblemHelper.NotFound("Инвайт не найден или уже использован.", http));

        var pairing = app.MapGroup(ApiRoutes.V1 + "/pairing").WithTags("Pairing").AllowAnonymous();

        pairing.MapGet("/preview", async (string code, InviteService service, CancellationToken ct) =>
            Results.Ok(await service.PreviewAsync(code, ct))).RequireRateLimiting("login");

        pairing.MapPost("/accept", async (
            PairAcceptRequest request, InviteService service, PairAcceptValidator validator,
            HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            var result = await service.AcceptAsync(request, ct);
            return result.IsValid
                ? Results.Ok(result.Accepted)
                : ProblemHelper.Fail(StatusCodes.Status409Conflict, result.ErrorCode!, result.Detail!, http);
        }).RequireRateLimiting("invite");

        return app;
    }
}

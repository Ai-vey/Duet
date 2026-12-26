using System.Security.Claims;
using Duet.Server.Auth;
using Duet.Server.Common;
using Duet.Server.Data;
using Duet.Shared.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Duet.Server.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRoutes.V1 + "/auth").WithTags("Auth");

        group.MapPost("/setup", async (
            SetupRequest request, AuthService service, SetupValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(ToErrors(validation), http);
            var result = await service.SetupAsync(request, ct);
            return result.IsValid
                ? Results.Ok(result.Tokens)
                : ProblemHelper.Fail(StatusCodes.Status409Conflict, result.ErrorCode!, result.Detail!, http);
        }).AllowAnonymous().RequireRateLimiting("setup");

        group.MapPost("/login", async (
            LoginRequest request, AuthService service, LoginValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(ToErrors(validation), http);
            var result = await service.LoginAsync(request, ct);
            if (result.IsValid) return Results.Ok(result.Tokens);
            var status = result.ErrorCode == ProblemCodes.LockedOut
                ? StatusCodes.Status429TooManyRequests : StatusCodes.Status401Unauthorized;
            return ProblemHelper.Fail(status, result.ErrorCode!, result.Detail!, http);
        }).AllowAnonymous().RequireRateLimiting("login");

        group.MapPost("/refresh", async (
            RefreshRequest request, AuthService service, RefreshValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(ToErrors(validation), http);
            var result = await service.RefreshAsync(request, ct);
            return result.IsValid
                ? Results.Ok(result.Tokens)
                : ProblemHelper.Fail(StatusCodes.Status401Unauthorized, result.ErrorCode!, result.Detail!, http);
        }).AllowAnonymous().RequireRateLimiting("login");

        group.MapPost("/logout", async (LogoutRequest request, AuthService service, CancellationToken ct) =>
        {
            await service.LogoutAsync(request.RefreshToken, ct);
            return Results.NoContent();
        }).RequireAuthorization();

        group.MapGet("/me", async (ClaimsPrincipal principal, DuetDbContext db, CancellationToken ct) =>
        {
            var userId = principal.UserId();
            var user = await db.Users.FirstOrDefaultAsync(x => x.Id == userId, ct);
            var coupleId = await db.CoupleMembers
                .Where(x => x.UserId == userId).Select(x => x.CoupleId).FirstAsync(ct);
            var couple = await db.Couples.FirstAsync(x => x.Id == coupleId, ct);
            return Results.Ok(AuthService.ToMe(user!, couple));
        }).RequireAuthorization();

        group.MapPost("/change-password", async (
            ChangePasswordRequest request, AuthService service, ChangePasswordValidator validator,
            ClaimsPrincipal principal, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(ToErrors(validation), http);
            var result = await service.ChangePasswordAsync(principal.UserId(), request, ct);
            return result.IsValid
                ? Results.NoContent()
                : ProblemHelper.Fail(StatusCodes.Status400BadRequest, result.ErrorCode!, result.Detail!, http);
        }).RequireAuthorization();

        group.MapPost("/fcm-token", async (
            FcmTokenRequest request, AuthService service, ClaimsPrincipal principal, CancellationToken ct) =>
        {
            await service.UpdateFcmTokenAsync(principal.UserId(), principal.DeviceId(), request.FcmToken, ct);
            return Results.NoContent();
        }).RequireAuthorization();

        return app;
    }

    internal static Dictionary<string, string[]> ToErrors(FluentValidation.Results.ValidationResult result) =>
        result.Errors.GroupBy(x => x.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(x => x.ErrorMessage).ToArray());
}

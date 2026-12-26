using System.Security.Claims;
using Duet.Server.Chat;
using Duet.Server.Common;
using Duet.Shared.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;

namespace Duet.Server.Endpoints;

public static class ChatEndpoints
{
    public static IEndpointRouteBuilder MapChatEndpoints(this IEndpointRouteBuilder app)
    {
        var messages = app.MapGroup(ApiRoutes.Chat.Messages).WithTags("Chat").RequireAuthorization();

        messages.MapGet("", async (
            ClaimsPrincipal principal, ChatService service, string? cursor, int limit = 50,
            CancellationToken ct = default) =>
            Results.Ok(await service.ListAsync(principal.CoupleId(), principal.UserId(), cursor, limit, ct)));

        messages.MapGet("/search", async (
            ClaimsPrincipal principal, ChatService service, string q, int limit = 50,
            CancellationToken ct = default) =>
            Results.Ok(await service.SearchAsync(principal.CoupleId(), principal.UserId(), q, limit, ct)));

        messages.MapPost("", async (
            ClaimsPrincipal principal, MessageUpsertDto request, ChatService service,
            MessageUpsertValidator validator, HttpContext http, CancellationToken ct = default) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            var result = await service.SendAsync(principal.CoupleId(), principal.UserId(), request, ct);
            return result.IsValid
                ? Results.Created($"{ApiRoutes.Chat.Messages}/{result.Value!.Id}", result.Value)
                : ProblemHelper.Fail(StatusCodes.Status400BadRequest, result.ErrorCode!, result.Detail!, http);
        });

        messages.MapPatch("/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, MessageEditDto request, ChatService service,
            MessageEditValidator validator, HttpContext http, CancellationToken ct = default) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            return MapResult(await service.EditAsync(principal.CoupleId(), principal.UserId(), id, request, ct), http);
        });

        messages.MapDelete("/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, ChatService service, HttpContext http, CancellationToken ct = default) =>
            MapResult(await service.DeleteAsync(principal.CoupleId(), principal.UserId(), id, ct), http));

        messages.MapPut("/{id:guid}/reactions", async (
            Guid id, ClaimsPrincipal principal, ReactionUpsertDto request, ChatService service,
            ReactionUpsertValidator validator, HttpContext http, CancellationToken ct = default) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            return MapResult(await service.SetReactionAsync(principal.CoupleId(), principal.UserId(), id, request.Emoji, ct), http);
        });

        messages.MapPost("/{id:guid}/pin", async (
            Guid id, ClaimsPrincipal principal, PinDto request, ChatService service,
            PinValidator validator, HttpContext http, CancellationToken ct = default) =>
        {
            if (id != request.MessageId)
                return ProblemHelper.ValidationFail(new Dictionary<string, string[]>
                    { ["messageId"] = ["Идентификатор сообщения в пути и теле не совпадает."] }, http);
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            return await service.SetPinAsync(principal.CoupleId(), principal.UserId(), request, ct)
                ? Results.NoContent()
                : ProblemHelper.NotFound("Сообщение не найдено.", http);
        });

        app.MapPost(ApiRoutes.Chat.Read, async (
            ClaimsPrincipal principal, ChatReadRequest request, ChatService service, CancellationToken ct = default) =>
            Results.Ok(await service.SetReadAsync(principal.CoupleId(), principal.UserId(), request, ct)))
            .WithTags("Chat").RequireAuthorization();

        return app;
    }

    internal static IResult MapResult<T>(ServiceResult<T> result, HttpContext? http) =>
        result.IsValid ? Results.Ok(result.Value) : MapError(result.ErrorCode!, result.Detail!, http);

    internal static IResult MapError(string code, string detail, HttpContext? http) => code switch
    {
        ProblemCodes.NotFound => ProblemHelper.NotFound(detail, http),
        ProblemCodes.Forbidden => ProblemHelper.Forbidden(detail, http),
        ProblemCodes.ConflictVersion => ProblemHelper.Conflict(code, detail, http),
        ProblemCodes.ValidationFailed => ProblemHelper.ValidationFail(
            new Dictionary<string, string[]> { ["request"] = [detail] }, http),
        _ => ProblemHelper.Fail(StatusCodes.Status400BadRequest, code, detail, http)
    };
}

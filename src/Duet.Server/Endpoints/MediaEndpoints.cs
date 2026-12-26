using System.Security.Claims;
using Duet.Server.Common;
using Duet.Server.Endpoints;
using Duet.Server.Storage;
using Duet.Shared.Contracts;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Duet.Server.Endpoints;

public static class MediaEndpoints
{
    public static IEndpointRouteBuilder MapMediaEndpoints(this IEndpointRouteBuilder app)
    {
        var uploads = app.MapGroup(ApiRoutes.Media.Uploads).WithTags("Media").RequireAuthorization();

        uploads.MapPost("", async (
            ClaimsPrincipal principal, UploadInitRequest request, MediaService service,
            UploadInitValidator validator, HttpContext http, CancellationToken ct) =>
        {
            var validation = await validator.ValidateAsync(request, ct);
            if (!validation.IsValid) return ProblemHelper.ValidationFail(AuthEndpoints.ToErrors(validation), http);
            var result = await service.InitUploadAsync(principal.CoupleId(), principal.UserId(), request, ct);
            return result.IsValid
                ? Results.Created($"{ApiRoutes.Media.Uploads}/{result.Value!.UploadId}", result.Value)
                : ChatEndpoints.MapError(result.ErrorCode!, result.Detail!, http);
        });

        uploads.MapGet("/{id:guid}", async (
            Guid id, ClaimsPrincipal principal, MediaService service, HttpContext http, CancellationToken ct) =>
            ChatEndpoints.MapResult(await service.StatusAsync(principal.CoupleId(), principal.UserId(), id, ct), http));

        uploads.MapPut("/{id:guid}/parts/{part:int}", async (
            Guid id, int part, ClaimsPrincipal principal, MediaService service,
            HttpContext http, CancellationToken ct) =>
        {
            using var ms = new MemoryStream();
            await http.Request.Body.CopyToAsync(ms, ct);
            return ChatEndpoints.MapResult(
                await service.PutPartAsync(principal.CoupleId(), principal.UserId(), id, part, ms.ToArray(), ct), http);
        });

        uploads.MapPost("/{id:guid}/complete", async (
            Guid id, ClaimsPrincipal principal, MediaService service, HttpContext http, CancellationToken ct) =>
            ChatEndpoints.MapResult(
                await service.CompleteUploadAsync(principal.CoupleId(), principal.UserId(), id, ct), http));

        app.MapGet(ApiRoutes.Media.Quota, async (
            ClaimsPrincipal principal, MediaService service, CancellationToken ct) =>
            Results.Ok(await service.GetQuotaAsync(principal.CoupleId(), ct)))
            .WithTags("Media").RequireAuthorization();

        app.MapGet(ApiRoutes.Media.ById, async (
            Guid id, ClaimsPrincipal principal, MediaService service, HttpContext http, CancellationToken ct) =>
            ChatEndpoints.MapResult(await service.GetAttachmentAsync(principal.CoupleId(), id, ct), http))
            .WithTags("Media").RequireAuthorization();

        app.MapGet(ApiRoutes.Media.Content, async (
            Guid id, ClaimsPrincipal principal, MediaService service, HttpContext http, CancellationToken ct) =>
        {
            var meta = await service.GetAttachmentAsync(principal.CoupleId(), id, ct);
            if (!meta.IsValid) return ChatEndpoints.MapError(meta.ErrorCode!, meta.Detail!, http);
            var path = await service.ResolveFilePathAsync(principal.CoupleId(), id, ct);
            return path is null
                ? ProblemHelper.NotFound("Файл отсутствует на диске.", http)
                : Results.File(path, meta.Value!.Mime, enableRangeProcessing: true);
        }).WithTags("Media").RequireAuthorization();

        app.MapGet(ApiRoutes.Media.Thumbnail, async (
            Guid id, ClaimsPrincipal principal, MediaService service, HttpContext http, CancellationToken ct) =>
        {
            var meta = await service.GetAttachmentAsync(principal.CoupleId(), id, ct);
            if (!meta.IsValid) return ChatEndpoints.MapError(meta.ErrorCode!, meta.Detail!, http);
            if (!meta.Value!.HasThumbnail)
                return ProblemHelper.NotFound("Превью не создано для этого файла.", http);
            var path = await service.ResolveThumbPathAsync(principal.CoupleId(), id, ct);
            return path is null
                ? ProblemHelper.NotFound("Файл превью отсутствует на диске.", http)
                : Results.File(path, "image/jpeg", enableRangeProcessing: true);
        }).WithTags("Media").RequireAuthorization();

        app.MapDelete(ApiRoutes.Media.ById, async (
            Guid id, ClaimsPrincipal principal, MediaService service, HttpContext http, CancellationToken ct) =>
            await service.DeleteAsync(principal.CoupleId(), principal.UserId(), id, ct)
                ? Results.NoContent()
                : ProblemHelper.NotFound("Файл не найден.", http))
            .WithTags("Media").RequireAuthorization();

        return app;
    }
}

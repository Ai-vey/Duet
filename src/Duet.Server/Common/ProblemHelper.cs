using Duet.Shared.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace Duet.Server.Common;

/// <summary>Единый формат ошибок ProblemDetails с машиночитаемым кодом и traceId.</summary>
public static class ProblemHelper
{
    public static IResult Fail(
        int status,
        string code,
        string title,
        string? detail = null,
        HttpContext? http = null,
        IDictionary<string, string[]>? errors = null)
    {
        var problem = new ProblemDetails
        {
            Type = $"https://httpstatuses.io/{status}",
            Title = title,
            Status = status,
            Detail = detail,
            Instance = http?.Request.Path
        };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = http?.TraceIdentifier;
        if (errors is not null)
            problem.Extensions["errors"] = errors;

        return Results.Problem(problem);
    }

    public static IResult Fail(int status, string code, string detail, HttpContext? http) =>
        Fail(status, code, ReasonPhrases.GetReasonPhrase(status) ?? "Ошибка.", detail, http);

    public static IResult ValidationFail(IDictionary<string, string[]> errors, HttpContext? http = null) =>
        Fail(StatusCodes.Status400BadRequest, ProblemCodes.ValidationFailed,
            "Ошибка валидации.", "Проверьте поля запроса.", http, errors);

    public static IResult NotFound(string detail = "Сущность не найдена.", HttpContext? http = null) =>
        Fail(StatusCodes.Status404NotFound, ProblemCodes.NotFound, "Не найдено.", detail, http);

    public static IResult Conflict(string code, string detail, HttpContext? http = null) =>
        Fail(StatusCodes.Status409Conflict, code, "Конфликт состояния.", detail, http);

    public static IResult Forbidden(string detail, HttpContext? http = null) =>
        Fail(StatusCodes.Status403Forbidden, ProblemCodes.Forbidden, "Доступ запрещён.", detail, http);
}

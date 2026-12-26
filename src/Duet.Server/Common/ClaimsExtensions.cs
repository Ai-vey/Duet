using System.Security.Claims;

namespace Duet.Server.Common;

/// <summary>Доступ к claims JWT access-токена.</summary>
public static class ClaimsExtensions
{
    public static Guid UserId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("sub")
            ?? throw new InvalidOperationException("В токене отсутствует sub."));

    public static Guid CoupleId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue("couple_id")
            ?? throw new InvalidOperationException("В токене отсутствует couple_id."));

    public static Guid DeviceId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue("device_id"), out var id) ? id : Guid.Empty;

    public static string Role(this ClaimsPrincipal principal) =>
        principal.FindFirstValue(ClaimTypes.Role) ?? principal.FindFirstValue("role") ?? string.Empty;
}

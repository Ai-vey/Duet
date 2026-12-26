using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Duet.Server.Configuration;
using Duet.Server.Data.Entities;
using Duet.Shared.Contracts;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Duet.Server.Auth;

/// <summary>Выпуск короткоживущего JWT access-токена (15 мин по умолчанию).</summary>
public sealed class JwtTokenService(IConfiguration configuration, IOptions<DuetOptions> options)
{
    private readonly SymmetricSecurityKey _key = new(Encoding.UTF8.GetBytes(
        configuration["Duet:JwtSigningKey"] ?? Environment.GetEnvironmentVariable("DUET_JWT_SIGNING_KEY")
        ?? throw new InvalidOperationException("Не задан ключ подписи JWT (Duet:JwtSigningKey / DUET_JWT_SIGNING_KEY).")));

    public (string Token, DateTimeOffset ExpiresAt) CreateAccessToken(User user, Guid coupleId, Guid deviceId)
    {
        var now = DateTimeOffset.UtcNow;
        var expires = now.AddMinutes(options.Value.AccessTokenMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim("couple_id", coupleId.ToString()),
            new Claim("device_id", deviceId.ToString()),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim("display_name", user.DisplayName)
        };

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims, "Bearer"),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            Issuer = "duet",
            Audience = "duet-clients",
            SigningCredentials = new SigningCredentials(_key, SecurityAlgorithms.HmacSha256)
        };

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        return (handler.CreateToken(descriptor) is JwtSecurityToken jwt
            ? handler.WriteToken(jwt)
            : throw new InvalidOperationException("Не удалось создать JWT."), expires);
    }
}

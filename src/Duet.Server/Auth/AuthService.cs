using System.Security.Cryptography;
using Duet.Server.Common;
using Duet.Server.Configuration;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Server.Domain;
using Duet.Shared.Crypto;
using Duet.Shared.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Duet.Server.Auth;

public sealed record AuthOutcome(
    bool IsValid,
    string? ErrorCode = null,
    string? Detail = null,
    TokenPair? Tokens = null,
    MeDto? Me = null)
{
    public static AuthOutcome Fail(string code, string detail) => new(false, code, detail);
    public static AuthOutcome Ok(TokenPair tokens, MeDto me) => new(true, null, null, tokens, me);
    public static AuthOutcome Done() => new(true);
}

/// <summary>Регистрация owner, вход, ротация refresh, привязка устройства, смена пароля.</summary>
public sealed class AuthService(
    DuetDbContext db,
    JwtTokenService jwt,
    IOptions<DuetOptions> options,
    ILogger<AuthService> logger)
{
    private readonly DuetOptions _options = options.Value;

    public async Task<AuthOutcome> SetupAsync(SetupRequest request, CancellationToken ct = default)
    {
        var canSetup = PairingRules.CanRunSetup(await db.Users.CountAsync(ct));
        if (!canSetup.IsValid)
            return AuthOutcome.Fail(canSetup.ErrorCode!, canSetup.Message!);

        var now = DateTimeOffset.UtcNow;
        var couple = new Couple
        {
            Id = Guid.NewGuid(),
            Status = CoupleStatus.Forming,
            MediaQuotaBytes = _options.DefaultMediaQuotaBytes,
            CreatedAt = now,
            UpdatedAt = now
        };
        var user = new User
        {
            Id = Guid.NewGuid(),
            Login = NormalizeLogin(request.Login),
            DisplayName = request.DisplayName.Trim(),
            Role = UserRole.Owner,
            PasswordHash = Argon2PasswordHasher.Hash(request.Password),
            PasswordChangedAt = now,
            LastSeenAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Couples.Add(couple);
        db.Users.Add(user);
        db.CoupleMembers.Add(new CoupleMember { CoupleId = couple.Id, UserId = user.Id, JoinedAt = now });

        var device = await UpsertDeviceAsync(user.Id, request.DeviceId, request.FcmToken, now, ct);
        var (tokens, _) = await IssueTokensAsync(user, couple.Id, device, null, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, couple.Id, user.Id, "user", user.Id, "setup",
            new Dictionary<string, string> { ["role"] = "Owner" }, now, ct);

        return AuthOutcome.Ok(tokens, ToMe(user, couple));
    }

    public async Task<AuthOutcome> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var login = NormalizeLogin(request.Login);
        var user = await db.Users.FirstOrDefaultAsync(x => x.Login == login, ct);
        if (user is null)
            return AuthOutcome.Fail(ProblemCodes.Unauthorized, "Неверный логин или пароль.");

        if (LockoutRules.IsLocked(user.LockedUntil, now))
            return AuthOutcome.Fail(ProblemCodes.LockedOut, "Вход временно заблокирован из-за неудачных попыток.");

        if (!Argon2PasswordHasher.Verify(request.Password, user.PasswordHash))
        {
            var (failedCount, lockedUntil) = LockoutRules.RegisterFailure(
                user.FailedLoginCount, _options.MaxFailedLogins, _options.LockoutMinutes, now);
            user.FailedLoginCount = failedCount;
            user.LockedUntil = lockedUntil;
            await db.SaveChangesAsync(ct);
            logger.LogWarning("Неудачный вход для пользователя {UserId}", user.Id);
            return AuthOutcome.Fail(ProblemCodes.Unauthorized, "Неверный логин или пароль.");
        }

        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.LastSeenAt = now;
        user.UpdatedAt = now;

        var coupleId = await db.CoupleMembers
            .Where(x => x.UserId == user.Id)
            .Select(x => x.CoupleId)
            .FirstAsync(ct);
        var couple = await db.Couples.FirstAsync(x => x.Id == coupleId, ct);
        var device = await UpsertDeviceAsync(user.Id, request.DeviceId, request.FcmToken, now, ct);
        var (tokens, _) = await IssueTokensAsync(user, coupleId, device, null, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, user.Id, "session", device.Id, "login",
            new Dictionary<string, string> { ["device"] = device.DeviceId.ToString() }, now, ct);

        return AuthOutcome.Ok(tokens, ToMe(user, couple));
    }

    public async Task<AuthOutcome> RefreshAsync(RefreshRequest request, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var hash = TokenHasher.Sha256(request.RefreshToken);
        var token = await db.RefreshTokens
            .FirstOrDefaultAsync(x => x.TokenHash == hash, ct);

        if (token is null)
            return AuthOutcome.Fail(ProblemCodes.Unauthorized, "Неизвестный refresh-токен.");

        if (token.RevokedAt is not null)
        {
            if (token.ReplacedById is not null)
            {
                var familyTokens = await db.RefreshTokens
                    .Where(x => x.FamilyId == token.FamilyId && x.RevokedAt == null)
                    .ToListAsync(ct);
                foreach (var t in familyTokens) t.RevokedAt = now;
                await db.SaveChangesAsync(ct);
                logger.LogWarning("Обнаружено повторное использование refresh-токена, семейство {FamilyId} отозвано", token.FamilyId);
            }
            return AuthOutcome.Fail(ProblemCodes.Unauthorized, "Refresh-токен отозван.");
        }

        var device = await db.Devices.FirstAsync(x => x.Id == token.DeviceRefId, ct);
        if (token.ExpiresAt <= now || device.DeviceId != request.DeviceId)
            return AuthOutcome.Fail(ProblemCodes.Unauthorized, "Refresh-токен истёк или привязан к другому устройству.");

        token.RevokedAt = now;
        token.LastUsedAt = now;
        var coupleId = await db.CoupleMembers
            .Where(x => x.UserId == token.UserId)
            .Select(x => x.CoupleId)
            .FirstAsync(ct);
        var couple = await db.Couples.FirstAsync(x => x.Id == coupleId, ct);
        var user = await db.Users.FirstAsync(x => x.Id == token.UserId, ct);
        var (tokens, newTokenId) = await IssueTokensAsync(user, coupleId, device, token.FamilyId, now, ct);
        token.ReplacedById = newTokenId;
        await db.SaveChangesAsync(ct);

        return AuthOutcome.Ok(tokens, ToMe(user, couple));
    }

    public async Task<bool> LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = TokenHasher.Sha256(refreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (token is null) return false;
        token.RevokedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task UpdateFcmTokenAsync(Guid userId, Guid deviceId, string fcmToken, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var device = await db.Devices.FirstOrDefaultAsync(x => x.UserId == userId && x.DeviceId == deviceId, ct);
        if (device is null)
        {
            db.Devices.Add(new Device
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                DeviceId = deviceId,
                Platform = "android",
                FcmToken = fcmToken,
                LastSeenAt = now,
                CreatedAt = now
            });
        }
        else
        {
            device.FcmToken = fcmToken;
            device.LastSeenAt = now;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Атомарная смена пароля вместе с rewrap DEK цикла на клиенте.</summary>
    public async Task<AuthOutcome> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == userId, ct);
        if (user is null)
            return AuthOutcome.Fail(ProblemCodes.NotFound, "Пользователь не найден.");

        if (!Argon2PasswordHasher.Verify(request.CurrentPassword, user.PasswordHash))
            return AuthOutcome.Fail(ProblemCodes.Unauthorized, "Текущий пароль неверен.");

        var profile = await db.CycleProfiles.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (profile is not null)
        {
            var r = request.CycleRewrap;
            if (r.Salt.Length != CycleCryptoRules.SaltBytes ||
                r.RecoverySalt.Length != CycleCryptoRules.SaltBytes ||
                r.WrappedDek.Length != CycleCryptoRules.WrappedDekBytes ||
                r.RecoveryWrappedDek.Length != CycleCryptoRules.WrappedDekBytes ||
                r.KeyVersion <= profile.KeyVersion)
                return AuthOutcome.Fail(ProblemCodes.ValidationFailed, "Некорректные параметры rewrap цикла.");

            profile.Salt = r.Salt;
            profile.WrappedDek = r.WrappedDek;
            profile.RecoverySalt = r.RecoverySalt;
            profile.RecoveryWrappedDek = r.RecoveryWrappedDek;
            profile.KeyVersion = r.KeyVersion;
            profile.Version = LwwRules.NextVersion(profile.Version);
            profile.UpdatedAt = now;
            await AuditAndChangeLogWriter.AppendChangeAsync(db,
                await GetCoupleIdAsync(userId, ct), SyncEntityType.CycleProfile, profile.Id,
                SyncOperation.Upsert, profile.Version, now, ct);
        }

        user.PasswordHash = Argon2PasswordHasher.Hash(request.NewPassword);
        user.PasswordChangedAt = now;
        user.UpdatedAt = now;
        await AuditAndChangeLogWriter.AuditAsync(db, await GetCoupleIdAsync(userId, ct), userId,
            "user", userId, "password_changed",
            new Dictionary<string, string> { ["key_version"] = (profile?.KeyVersion ?? 0).ToString() }, now, ct);

        return AuthOutcome.Done();
    }

    private async Task<Guid> GetCoupleIdAsync(Guid userId, CancellationToken ct) =>
        await db.CoupleMembers.Where(x => x.UserId == userId).Select(x => x.CoupleId).FirstAsync(ct);

    internal async Task<Device> UpsertDeviceAsync(Guid userId, Guid clientDeviceId, string? fcmToken, DateTimeOffset now, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(x => x.UserId == userId && x.DeviceId == clientDeviceId, ct);
        if (device is null)
        {
            device = new Device
            {
                Id = Guid.NewGuid(),
                UserId = userId,
                DeviceId = clientDeviceId,
                Platform = "android",
                FcmToken = fcmToken,
                LastSeenAt = now,
                CreatedAt = now
            };
            db.Devices.Add(device);
        }
        else
        {
            device.LastSeenAt = now;
            if (!string.IsNullOrWhiteSpace(fcmToken)) device.FcmToken = fcmToken;
        }
        return device;
    }

    internal async Task<(TokenPair Pair, Guid RefreshTokenId)> IssueTokensAsync(
        User user, Guid coupleId, Device device, Guid? familyId, DateTimeOffset now, CancellationToken ct)
    {
        var (access, accessExpires) = jwt.CreateAccessToken(user, coupleId, device.DeviceId);
        var refresh = TokenHasher.NewOpaqueToken();
        var refreshExpires = now.AddDays(_options.RefreshTokenDays);
        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            DeviceRefId = device.Id,
            TokenHash = TokenHasher.Sha256(refresh),
            FamilyId = familyId ?? Guid.NewGuid(),
            ExpiresAt = refreshExpires,
            LastUsedAt = now,
            CreatedAt = now
        };
        db.RefreshTokens.Add(entity);
        await db.SaveChangesAsync(ct);
        return (new TokenPair(access, accessExpires, refresh, refreshExpires), entity.Id);
    }

    private static string NormalizeLogin(string login) => login.Trim().ToLowerInvariant();

    internal static MeDto ToMe(User user, Couple couple) =>
        new(user.Id, user.Login, user.DisplayName, user.Role, couple.Id, couple.Status, user.CreatedAt);
}

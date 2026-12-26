using System.Security.Cryptography;
using Duet.Server.Auth;
using Duet.Server.Common;
using Duet.Server.Configuration;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Server.Domain;
using Duet.Shared.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Duet.Server.Pairing;

public sealed record InviteOutcome(bool IsValid, string? ErrorCode = null, string? Detail = null,
    InviteCreatedDto? Created = null, PairAcceptResult? Accepted = null);

/// <summary>Одноразовый инвайт (TTL 24ч, в БД только хэш) и присоединение второго участника.</summary>
public sealed class InviteService(
    DuetDbContext db,
    AuthService auth,
    IOptions<DuetOptions> options)
{
    private readonly DuetOptions _options = options.Value;

    public async Task<InviteOutcome> CreateAsync(Guid ownerUserId, CancellationToken ct = default)
    {
        var owner = await db.Users.FirstOrDefaultAsync(x => x.Id == ownerUserId, ct);
        if (owner is null || owner.Role != UserRole.Owner)
            return new InviteOutcome(false, ProblemCodes.Forbidden, "Создавать инвайты может только owner.");

        var coupleId = await db.CoupleMembers
            .Where(x => x.UserId == ownerUserId)
            .Select(x => x.CoupleId)
            .FirstAsync(ct);

        var now = DateTimeOffset.UtcNow;
        var activeInvites = await db.Invites
            .Where(x => x.CoupleId == coupleId && x.UsedAt == null && x.RevokedAt == null && x.ExpiresAt > now)
            .ToListAsync(ct);
        foreach (var old in activeInvites) old.RevokedAt = now;

        var code = TokenHasher.NewInviteCode();
        var invite = new Invite
        {
            Id = Guid.NewGuid(),
            CoupleId = coupleId,
            CreatedBy = ownerUserId,
            CodeHash = TokenHasher.Sha256(code),
            ExpiresAt = now.AddHours(_options.InviteTtlHours),
            CreatedAt = now
        };
        db.Invites.Add(invite);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, ownerUserId, "invite", invite.Id, "created",
            new Dictionary<string, string> { ["ttl_hours"] = _options.InviteTtlHours.ToString() }, now, ct);

        var dto = new InviteDto(invite.Id, invite.CreatedBy, invite.ExpiresAt, null, null, invite.CreatedAt);
        return new InviteOutcome(true, Created: new InviteCreatedDto(dto, code, $"duet://pair?code={code}"));
    }

    public async Task<IReadOnlyList<InviteDto>> ListAsync(Guid ownerUserId, CancellationToken ct = default)
    {
        var coupleId = await db.CoupleMembers
            .Where(x => x.UserId == ownerUserId)
            .Select(x => x.CoupleId)
            .FirstAsync(ct);

        return await db.Invites
            .Where(x => x.CoupleId == coupleId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(50)
            .Select(x => new InviteDto(x.Id, x.CreatedBy, x.ExpiresAt, x.UsedAt, x.RevokedAt, x.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<bool> RevokeAsync(Guid ownerUserId, Guid inviteId, CancellationToken ct = default)
    {
        var coupleId = await db.CoupleMembers
            .Where(x => x.UserId == ownerUserId)
            .Select(x => x.CoupleId)
            .FirstAsync(ct);
        var invite = await db.Invites.FirstOrDefaultAsync(x => x.Id == inviteId && x.CoupleId == coupleId, ct);
        if (invite is null || invite.UsedAt is not null) return false;
        invite.RevokedAt = DateTimeOffset.UtcNow;
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, ownerUserId, "invite", invite.Id, "revoked",
            null, invite.RevokedAt.Value, ct);
        return true;
    }

    public async Task<PairPreviewDto> PreviewAsync(string code, CancellationToken ct = default)
    {
        var invite = await FindByCodeAsync(code, ct);
        if (invite is null) return new PairPreviewDto(false, null);
        var now = DateTimeOffset.UtcNow;
        var valid = PairingRules.CanAcceptInvite(invite, now, _options.InviteTtlHours).IsValid;
        return new PairPreviewDto(valid, valid ? invite.ExpiresAt : null);
    }

    public async Task<InviteOutcome> AcceptAsync(PairAcceptRequest request, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var invite = await FindByCodeAsync(request.Code, ct);
        if (invite is null)
            return new InviteOutcome(false, ProblemCodes.InviteInvalidOrExpired, "Инвайт-код не найден.");

        var check = PairingRules.CanAcceptInvite(invite, now, _options.InviteTtlHours);
        if (!check.IsValid)
            return new InviteOutcome(false, check.ErrorCode, check.Message);

        var couple = await db.Couples.FirstAsync(x => x.Id == invite.CoupleId, ct);
        var currentMembers = await db.CoupleMembers.CountAsync(x => x.CoupleId == couple.Id, ct);
        var login = request.Login.Trim().ToLowerInvariant();
        var alreadyInCouple = await db.Users.AnyAsync(x => x.Login == login, ct);

        var memberCheck = PairingRules.CanAddMember(currentMembers, couple.Status, alreadyInCouple);
        if (!memberCheck.IsValid)
            return new InviteOutcome(false, memberCheck.ErrorCode, memberCheck.Message);

        var user = new User
        {
            Id = Guid.NewGuid(),
            Login = login,
            DisplayName = request.DisplayName.Trim(),
            Role = UserRole.Member,
            PasswordHash = Argon2PasswordHasher.Hash(request.Password),
            PasswordChangedAt = now,
            LastSeenAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        // Сначала фиксируем второго участника при статусе Forming: триггер
        // couple_inactive требует ровно 2 участника при переходе в Active.
        db.CoupleMembers.Add(new CoupleMember { CoupleId = couple.Id, UserId = user.Id, JoinedAt = now });
        await db.SaveChangesAsync(ct);
        couple.Status = PairingRules.ResolveCoupleStatus(currentMembers + 1);
        couple.UpdatedAt = now;
        invite.UsedAt = now;
        await db.SaveChangesAsync(ct);

        var device = await auth.UpsertDeviceAsync(user.Id, request.DeviceId, request.FcmToken, now, ct);
        var (tokens, _) = await auth.IssueTokensAsync(user, couple.Id, device, null, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, couple.Id, user.Id, "couple", couple.Id, "paired",
            new Dictionary<string, string> { ["member_count"] = (currentMembers + 1).ToString() }, now, ct);

        return new InviteOutcome(true, Accepted: new PairAcceptResult(tokens, couple.Id));
    }

    private async Task<Invite?> FindByCodeAsync(string code, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var hash = TokenHasher.Sha256(code.Trim().ToUpperInvariant());
        var invites = await db.Invites
            .Where(x => x.UsedAt == null && x.RevokedAt == null)
            .ToListAsync(ct);
        return invites.FirstOrDefault(x => CryptographicOperations.FixedTimeEquals(x.CodeHash, hash));
    }
}

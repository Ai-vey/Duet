using Duet.Server.Common;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Server.Hubs;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Duet.Server.Cycle;

/// <summary>
/// Цикл: сервер хранит только enc_payload (AES-256-GCM), не имеет ключа и не видит дат.
/// Профиль и записи приватны для владелицы и НЕ попадают в парный change_log.
/// Шаринг — явный opt-in с уровнем none/hints/dates, управляет только owner.
/// </summary>
public sealed class CycleService(DuetDbContext db, IHubContext<DuetHub> hub)
{
    public async Task<ServiceResult<CycleProfileDto>> GetProfileAsync(Guid userId, CancellationToken ct = default)
    {
        var row = await db.CycleProfiles.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        return row is null
            ? ServiceResult<CycleProfileDto>.Fail(ProblemCodes.NotFound, "Профиль цикла не создан.")
            : ServiceResult<CycleProfileDto>.Ok(ToDto(row));
    }

    public async Task<ServiceResult<CycleProfileDto>> UpsertProfileAsync(
        Guid userId, CycleProfileUpsertDto request, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var row = await db.CycleProfiles.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        var currentVersion = row?.Version ?? 0;
        if (currentVersion != request.BaseVersion)
            return ServiceResult<CycleProfileDto>.Fail(ProblemCodes.ConflictVersion, "Профиль цикла изменён на другом устройстве.");

        if (row is null)
        {
            row = new CycleProfile { Id = Guid.NewGuid(), UserId = userId, CreatedAt = now };
            db.CycleProfiles.Add(row);
        }
        row.EncPayload = request.EncPayload;
        row.Salt = request.Salt;
        row.WrappedDek = request.WrappedDek;
        row.RecoverySalt = request.RecoverySalt;
        row.RecoveryWrappedDek = request.RecoveryWrappedDek;
        row.KeyVersion = request.KeyVersion;
        row.Version = currentVersion + 1;
        row.UpdatedAt = now;

        await AuditAndChangeLogWriter.AuditAsync(db, null, userId, "CycleProfile", row.Id,
            currentVersion == 0 ? "created" : "updated",
            new Dictionary<string, string>
            {
                ["key_version"] = row.KeyVersion.ToString(),
                ["payload_length"] = row.EncPayload.Length.ToString()
            }, now, ct);

        return ServiceResult<CycleProfileDto>.Ok(ToDto(row));
    }

    public async Task<PagedResult<CycleEntryDto>> ListEntriesAsync(
        Guid userId, string? cursor, int limit, CancellationToken ct = default)
    {
        var query = db.CycleEntries.Where(x => x.UserId == userId && x.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(cursor) && CursorCodec.TryDecode(cursor, out var time, out _))
            query = query.Where(x => x.CreatedAt < time);

        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(Math.Clamp(limit, 1, 200) + 1).ToListAsync(ct);
        var hasMore = rows.Count > limit;
        var page = hasMore ? rows.Take(limit).ToList() : rows;
        var next = hasMore && page.Count > 0 ? CursorCodec.Encode(page[^1].CreatedAt, page[^1].Id) : null;
        return new PagedResult<CycleEntryDto>(page.Select(ToDto).ToList(), next, hasMore);
    }

    public async Task<ServiceResult<CycleEntryDto>> UpsertEntryAsync(
        Guid userId, CycleEntryUpsertDto request, CancellationToken ct = default)
    {
        var row = await db.CycleEntries.FirstOrDefaultAsync(
            x => x.UserId == userId && x.ClientGuid == request.ClientGuid, ct);
        if (row is not null)
        {
            if (request.BaseVersion is { } baseVersion && row.Version != baseVersion)
                return ServiceResult<CycleEntryDto>.Fail(ProblemCodes.ConflictVersion, "Запись цикла изменена на другом устройстве.");
            return ServiceResult<CycleEntryDto>.Ok(ToDto(row));
        }
        if (request.BaseVersion is not null)
            return ServiceResult<CycleEntryDto>.Fail(ProblemCodes.NotFound, "Запись цикла не найдена.");

        var now = DateTimeOffset.UtcNow;
        row = new CycleEntry { Id = Guid.NewGuid(), UserId = userId, ClientGuid = request.ClientGuid, CreatedAt = now };
        db.CycleEntries.Add(row);
        row.EncPayload = request.EncPayload;
        row.Version++;
        row.UpdatedAt = now;

        await AuditAndChangeLogWriter.AuditAsync(db, null, userId, "CycleEntry", row.Id,
            row.Version == 1 ? "created" : "updated",
            new Dictionary<string, string> { ["payload_length"] = row.EncPayload.Length.ToString(), ["version"] = row.Version.ToString() },
            now, ct);
        return ServiceResult<CycleEntryDto>.Ok(ToDto(row));
    }

    public async Task<ServiceResult<CycleEntryDto>> DeleteEntryAsync(
        Guid userId, Guid id, CancellationToken ct = default)
    {
        var row = await db.CycleEntries.FirstOrDefaultAsync(x => x.Id == id && x.UserId == userId && x.DeletedAt == null, ct);
        if (row is null)
            return ServiceResult<CycleEntryDto>.Fail(ProblemCodes.NotFound, "Запись цикла не найдена.");

        var now = DateTimeOffset.UtcNow;
        row.DeletedAt = now;
        row.EncPayload = [];
        row.Version++;
        row.UpdatedAt = now;
        await AuditAndChangeLogWriter.AuditAsync(db, null, userId, "CycleEntry", id, "deleted", null, now, ct);
        return ServiceResult<CycleEntryDto>.Ok(ToDto(row));
    }

    public async Task<ServiceResult<CycleShareDto>> GetShareAsync(
        Guid coupleId, Guid userId, CancellationToken ct = default)
    {
        var row = await db.CycleShares.FirstOrDefaultAsync(
            x => x.CoupleId == coupleId && (x.OwnerUserId == userId || x.PartnerUserId == userId), ct);
        return row is null
            ? ServiceResult<CycleShareDto>.Ok(new CycleShareDto(CycleShareLevel.None, null, 0, DateTimeOffset.MinValue))
            : ServiceResult<CycleShareDto>.Ok(ToDto(row));
    }

    public async Task<ServiceResult<CycleShareDto>> UpsertShareAsync(
        Guid coupleId, Guid ownerUserId, CycleShareUpsertDto request, CancellationToken ct = default)
    {
        var owner = await db.Users.FirstOrDefaultAsync(x => x.Id == ownerUserId, ct);
        if (owner is null || owner.Role != UserRole.Owner)
            return ServiceResult<CycleShareDto>.Fail(ProblemCodes.Forbidden, "Управлять шарингом цикла может только владелица.");
        if (request.Level == CycleShareLevel.None && request.EncPayload is not null)
            return ServiceResult<CycleShareDto>.Fail(ProblemCodes.ValidationFailed, "При уровне None payload должен отсутствовать.");
        if (request.Level != CycleShareLevel.None && request.EncPayload is null)
            return ServiceResult<CycleShareDto>.Fail(ProblemCodes.ValidationFailed, "Для шаринга требуется зашифрованный payload.");

        var row = await db.CycleShares.FirstOrDefaultAsync(x => x.CoupleId == coupleId, ct);
        var currentVersion = row?.Version ?? 0;
        if (currentVersion != request.BaseVersion)
            return ServiceResult<CycleShareDto>.Fail(ProblemCodes.ConflictVersion, "Настройка шаринга изменена.");

        var partner = await db.CoupleMembers
            .Where(x => x.CoupleId == coupleId && x.UserId != ownerUserId)
            .Select(x => x.UserId).FirstOrDefaultAsync(ct);
        if (partner == Guid.Empty)
            return ServiceResult<CycleShareDto>.Fail(ProblemCodes.ValidationFailed, "Пара ещё не сформирована.");

        var now = DateTimeOffset.UtcNow;
        if (row is null)
        {
            row = new CycleShare
            {
                Id = Guid.NewGuid(), CoupleId = coupleId, OwnerUserId = ownerUserId,
                PartnerUserId = partner, CreatedAt = now
            };
            db.CycleShares.Add(row);
        }
        row.Level = request.Level;
        row.EncPayload = request.EncPayload;
        row.Version = currentVersion + 1;
        row.UpdatedAt = now;

        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, ownerUserId, "CycleShare", row.Id, "updated",
            new Dictionary<string, string> { ["level"] = row.Level.ToString(), ["payload_length"] = (row.EncPayload?.Length ?? 0).ToString() },
            now, ct);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.CycleShare, row.Id,
            SyncOperation.Upsert, row.Version, now, ct);

        var dto = ToDto(row);
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(HubMethods.CycleShareUpdated, dto, ct);
        return ServiceResult<CycleShareDto>.Ok(dto);
    }

    private static CycleProfileDto ToDto(CycleProfile x) =>
        new(x.EncPayload, x.Salt, x.WrappedDek, x.RecoverySalt, x.RecoveryWrappedDek,
            x.KeyVersion, x.Version, x.UpdatedAt);

    private static CycleEntryDto ToDto(CycleEntry x) =>
        new(x.Id, x.EncPayload, x.Version, x.CreatedAt, x.UpdatedAt, x.DeletedAt);

    private static CycleShareDto ToDto(CycleShare x) =>
        new(x.Level, x.EncPayload, x.Version, x.UpdatedAt);
}

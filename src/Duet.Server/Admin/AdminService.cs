using System.Security.Cryptography;
using Duet.Server.Auth;
using Duet.Server.Common;
using Duet.Server.Configuration;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Server.Storage;
using Duet.Shared.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Duet.Server.Admin;

/// <summary>
/// Админ-логика (только role=owner): метрики, сессии, квоты, storage-метаданные, бэкапы.
/// Ни одного тела сообщения, вложения или расшифрованных данных цикла.
/// </summary>
public sealed class AdminService(
    DuetDbContext db,
    SmartService smart,
    BackupService backups,
    IPushSender push,
    IOptions<DuetOptions> duetOptions)
{
    private readonly DuetOptions _duet = duetOptions.Value;

    public async Task<AdminDashboardDto> DashboardAsync(CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var onlineSince = now.AddMinutes(-5);
        var online = await db.Devices.CountAsync(x => x.LastSeenAt >= onlineSince, ct);
        var weekAgo = now.AddDays(-7);

        var counts = new Dictionary<string, long>
        {
            ["users"] = await db.Users.LongCountAsync(ct),
            ["couples"] = await db.Couples.LongCountAsync(ct),
            ["active_couples"] = await db.Couples.LongCountAsync(x => x.Status == CoupleStatus.Active, ct),
            ["devices"] = await db.Devices.LongCountAsync(ct),
            ["tasks"] = await db.Tasks.LongCountAsync(ct),
            ["events"] = await db.Events.LongCountAsync(ct),
            ["messages"] = await db.Messages.LongCountAsync(x => x.DeletedAt == null, ct),
            ["attachments"] = await db.Attachments.LongCountAsync(x => x.DeletedAt == null, ct),
            ["audit_logs"] = await db.AuditLogs.LongCountAsync(ct)
        };

        long dbSize = 0;
        double deadPct = 0;
        if (db.Database.IsRelational())
        {
            dbSize = (await db.Database.SqlQueryRaw<long>(
                "SELECT pg_database_size(current_database()) AS \"Value\"").ToListAsync(ct)).FirstOrDefault();
            deadPct = (await db.Database.SqlQueryRaw<double>(
                """
                SELECT COALESCE(sum(n_dead_tup)::float8 / NULLIF(sum(n_live_tup + n_dead_tup), 0) * 100, 0) AS "Value"
                FROM pg_stat_user_tables WHERE schemaname = 'public'
                """).ToListAsync(ct)).FirstOrDefault();
        }

        var mediaBytes = await db.Attachments.Where(x => x.DeletedAt == null).SumAsync(x => x.SizeBytes, ct);
        var growth = await db.Attachments.Where(x => x.CreatedAt >= weekAgo).SumAsync(x => x.SizeBytes, ct);
        var quotas = await db.Couples.SumAsync(x => x.MediaQuotaBytes, ct);

        return new AdminDashboardDto(online, counts, dbSize, deadPct, mediaBytes, growth,
            quotas > 0 ? quotas : _duet.DefaultMediaQuotaBytes, smart.ReadStatus());
    }

    public async Task<IReadOnlyList<AdminUserDto>> UsersAsync(CancellationToken ct = default) =>
        await db.Users.OrderBy(x => x.CreatedAt).Select(x => new AdminUserDto(
            x.Id, x.Login, x.DisplayName, x.Role,
            db.CoupleMembers.Where(m => m.UserId == x.Id).Select(m => (Guid?)m.CoupleId).FirstOrDefault(),
            x.LastSeenAt, x.LockedUntil != null && x.LockedUntil > DateTimeOffset.UtcNow))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<AdminSessionDto>> SessionsAsync(CancellationToken ct = default) =>
        await db.RefreshTokens
            .Where(x => x.RevokedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new AdminSessionDto(
                x.Id, x.UserId, db.Users.Where(u => u.Id == x.UserId).Select(u => u.Login).FirstOrDefault() ?? "",
                db.Devices.Where(d => d.Id == x.DeviceRefId).Select(d => d.DeviceId).FirstOrDefault(),
                x.ExpiresAt, x.LastUsedAt))
            .ToListAsync(ct);

    public async Task<bool> RevokeSessionAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        var token = await db.RefreshTokens.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (token is null || token.RevokedAt is not null) return false;
        var now = DateTimeOffset.UtcNow;
        token.RevokedAt = now;
        await AuditAndChangeLogWriter.AuditAsync(db, null, actorId, "session", id, "admin_revoke", null, now, ct);
        return true;
    }

    public async Task<bool> UpdateQuotaAsync(Guid coupleId, AdminQuotaUpdateDto request, Guid actorId,
        CancellationToken ct = default)
    {
        var couple = await db.Couples.FirstOrDefaultAsync(x => x.Id == coupleId, ct);
        if (couple is null) return false;
        var now = DateTimeOffset.UtcNow;
        couple.MediaQuotaBytes = request.MediaQuotaBytes;
        couple.UpdatedAt = now;
        var setting = await db.Settings
            .Where(x => x.Scope == "couple" && x.OwnerId == coupleId && x.Key == "media_quota_bytes")
            .OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
        var json = System.Text.Json.JsonSerializer.Serialize(request.MediaQuotaBytes);
        if (setting is null)
            db.Settings.Add(new Setting
            {
                Id = Guid.NewGuid(), Scope = "couple", OwnerId = coupleId,
                Key = "media_quota_bytes", Value = json, UpdatedAt = now
            });
        else { setting.Value = json; setting.UpdatedAt = now; }
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "couple", coupleId, "quota_updated",
            new Dictionary<string, string> { ["media_quota_bytes"] = request.MediaQuotaBytes.ToString() }, now, ct);
        return true;
    }

    public async Task<IReadOnlyList<AdminCoupleQuotaDto>> QuotasAsync(CancellationToken ct = default)
    {
        var couples = await db.Couples.OrderBy(x => x.CreatedAt).ToListAsync(ct);
        var used = await db.Attachments.Where(x => x.DeletedAt == null)
            .GroupBy(x => x.CoupleId)
            .Select(g => new { CoupleId = g.Key, Bytes = g.Sum(x => x.SizeBytes) })
            .ToDictionaryAsync(x => x.CoupleId, x => x.Bytes, ct);
        return couples.Select(c =>
        {
            var bytes = used.GetValueOrDefault(c.Id);
            var pct = c.MediaQuotaBytes > 0 ? (double)bytes / c.MediaQuotaBytes * 100 : 100;
            return new AdminCoupleQuotaDto(c.Id, c.Status, bytes, c.MediaQuotaBytes, pct,
                pct >= StorageOptions.QuotaWarningPercent, pct >= StorageOptions.QuotaBlockPercent);
        }).ToList();
    }

    public async Task<IReadOnlyList<AdminStorageItemDto>> StorageAsync(int skip, int limit,
        CancellationToken ct = default) =>
        await db.Attachments.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .Skip(Math.Max(0, skip)).Take(Math.Clamp(limit, 1, 200))
            .Select(x => new AdminStorageItemDto(
                x.Id, x.CoupleId, x.UploaderId, x.Path, x.Mime, x.SizeBytes, x.Sha256, x.Status, x.CreatedAt))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<AdminLogDto>> LogsAsync(long after, int limit, CancellationToken ct = default) =>
        await db.AuditLogs.Where(x => x.Id > after).OrderBy(x => x.Id).Take(Math.Clamp(limit, 1, 200))
            .Select(x => new AdminLogDto(x.Id, x.OccurredAt, "audit",
                $"{x.Action} {x.EntityType} {x.EntityId}"))
            .ToListAsync(ct);

    public Task<string?> BackupNowAsync(CancellationToken ct = default) => backups.RunAsync(ct);

    public Task<(bool Enabled, int HourUtc)> GetBackupScheduleAsync(CancellationToken ct = default) =>
        backups.GetScheduleAsync(ct);

    public async Task SetBackupScheduleAsync(AdminBackupScheduleDto request, CancellationToken ct = default) =>
        await backups.SetScheduleAsync(request.Enabled, request.HourUtc, ct);

    public async Task BroadcastPushAsync(AdminBroadcastPushRequest request, CancellationToken ct = default)
    {
        var tokens = await db.Devices.Where(x => x.PushEnabled && x.FcmToken != null && x.FcmToken != "")
            .Select(x => x.FcmToken!).ToListAsync(ct);
        await push.SendDataOnlyAsync(tokens, new Dictionary<string, string>
        {
            ["type"] = "tickle",
            ["reason"] = string.IsNullOrWhiteSpace(request.Reason) ? "admin_broadcast" : request.Reason
        }, ct);
    }

    /// <summary>Сброс пароля отзывает все сессии; ключ шифрования цикла восстановить нельзя.</summary>
    public async Task<AdminResetPasswordResult?> ResetPasswordAsync(Guid id, Guid actorId, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (user is null) return null;
        var temp = Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        var temporaryPassword = $"Duet-{temp[..6]}-{temp[6..]}-{temp[..4]}!";
        var now = DateTimeOffset.UtcNow;
        user.PasswordHash = Argon2PasswordHasher.Hash(temporaryPassword);
        user.PasswordChangedAt = now;
        user.FailedLoginCount = 0;
        user.LockedUntil = null;
        user.UpdatedAt = now;
        await db.RefreshTokens.Where(x => x.UserId == id && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, now), ct);
        await AuditAndChangeLogWriter.AuditAsync(db, null, actorId, "user", id, "admin_reset_password", null, now, ct);
        return new AdminResetPasswordResult(temporaryPassword,
            "Все сессии отозваны. Данные цикла зашифрованы ключом на основе старого пароля и без него не восстановимы.");
    }
}

using System.Text.Json;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Shared.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Duet.Server.Common;

/// <summary>
/// Запись аудита и потока изменений. В аудит передаются ТОЛЬКО безопасные метаданные
/// (идентификаторы, статусы, длины), никогда body сообщений, enc_payload или пути файлов.
/// </summary>
public static class AuditAndChangeLogWriter
{
    public static async Task AuditAsync(
        DuetDbContext db,
        Guid? coupleId,
        Guid? actorUserId,
        string entityType,
        Guid? entityId,
        string action,
        IReadOnlyDictionary<string, string>? safeMetadata = null,
        DateTimeOffset utcNow = default,
        CancellationToken ct = default)
    {
        db.AuditLogs.Add(new AuditLog
        {
            CoupleId = coupleId,
            ActorUserId = actorUserId,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            Metadata = safeMetadata is null ? null : JsonSerializer.Serialize(safeMetadata),
            OccurredAt = utcNow == default ? DateTimeOffset.UtcNow : utcNow
        });
        await db.SaveChangesAsync(ct);
    }

    public static async Task<long> AppendChangeAsync(
        DuetDbContext db,
        Guid coupleId,
        SyncEntityType entityType,
        Guid entityId,
        SyncOperation op,
        long version,
        DateTimeOffset utcNow,
        CancellationToken ct = default)
    {
        var entry = db.ChangeLog.Add(new ChangeLogRecord
        {
            CoupleId = coupleId,
            EntityType = entityType.ToString(),
            EntityId = entityId,
            Op = op.ToString().ToLowerInvariant(),
            Version = version,
            OccurredAt = utcNow
        });
        await db.SaveChangesAsync(ct);
        return entry.Entity.Id;
    }
}

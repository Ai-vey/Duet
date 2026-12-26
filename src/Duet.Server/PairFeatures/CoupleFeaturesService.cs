using System.Security.Cryptography;
using Duet.Server.Common;
using Duet.Server.Configuration;
using Duet.Server.Domain;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Server.Hubs;
using Duet.Shared.Contracts;
using Duet.Shared.Couple;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Duet.Server.PairFeatures;

/// <summary>
/// Парные фичи (Ф7 v1.1): общие списки, отсчёт годовщин, стрики, объятия,
/// недельный дайджест и «капсула года». Все границы дат — UTC.
/// </summary>
public sealed class CoupleFeaturesService(
    DuetDbContext db,
    IHubContext<DuetHub> hub,
    IOptions<StorageOptions> storage)
{
    private static DateTimeOffset UtcDayStart(DateOnly day) =>
        new(day.Year, day.Month, day.Day, 0, 0, 0, TimeSpan.Zero);

    private async Task TickleAsync(Guid coupleId, string method, Guid entityId, CancellationToken ct) =>
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(
            method, new CoupleFeatureChangedEvent(method, entityId, DateTimeOffset.UtcNow), ct);

    // ── Общие списки ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<SharedListDto>> ListListsAsync(Guid coupleId, CancellationToken ct = default) =>
        (await db.SharedLists
            .Where(x => x.CoupleId == coupleId && x.DeletedAt == null)
            .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id)
            .ToListAsync(ct))
        .Select(ToListDto).ToList();

    public async Task<IReadOnlyList<SharedListItemDto>> ListItemsAsync(
        Guid coupleId, Guid listId, CancellationToken ct = default)
    {
        var list = await db.SharedLists.FirstOrDefaultAsync(x => x.Id == listId && x.CoupleId == coupleId, ct);
        if (list is null) return [];
        return (await db.SharedListItems
            .Where(x => x.ListId == listId && x.DeletedAt == null)
            .OrderBy(x => x.Position).ThenBy(x => x.CreatedAt)
            .ToListAsync(ct))
            .Select(ToItemDto).ToList();
    }

    public async Task<ServiceResult<SharedListDto>> CreateListAsync(
        Guid coupleId, Guid actorId, SharedListUpsertDto request, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;
        var entity = new SharedList
        {
            Id = Guid.NewGuid(),
            CoupleId = coupleId,
            CreatedBy = actorId,
            Title = request.Title.Trim(),
            Emoji = string.IsNullOrWhiteSpace(request.Emoji) ? "🛒" : request.Emoji.Trim(),
            Color = string.IsNullOrWhiteSpace(request.Color) ? "#A5B4FC" : request.Color.Trim(),
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.SharedLists.Add(entity);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.SharedList,
            entity.Id, SyncOperation.Upsert, entity.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "shared_list", entity.Id, "created", null, now, ct);
        var dto = ToListDto(entity);
        await TickleAsync(coupleId, HubMethods.ListChanged, entity.Id, ct);
        return ServiceResult<SharedListDto>.Ok(dto);
    }

    public async Task<ServiceResult<SharedListDto>> UpdateListAsync(
        Guid coupleId, Guid actorId, Guid id, SharedListUpsertDto request, CancellationToken ct = default)
    {
        var entity = await db.SharedLists.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId && x.DeletedAt == null, ct);
        if (entity is null) return ServiceResult<SharedListDto>.Fail(ProblemCodes.NotFound, "Список не найден.");
        if (request.BaseVersion is not null && request.BaseVersion != entity.Version)
            return ServiceResult<SharedListDto>.Fail(ProblemCodes.ConflictVersion,
                $"Версия устарела: ожидалась {request.BaseVersion}, актуальна {entity.Version}.");

        var now = DateTimeOffset.UtcNow;
        entity.Title = request.Title.Trim();
        entity.Emoji = string.IsNullOrWhiteSpace(request.Emoji) ? entity.Emoji : request.Emoji.Trim();
        entity.Color = string.IsNullOrWhiteSpace(request.Color) ? entity.Color : request.Color.Trim();
        entity.Version = LwwRules.NextVersion(entity.Version);
        entity.UpdatedAt = now;
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.SharedList,
            entity.Id, SyncOperation.Upsert, entity.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "shared_list", entity.Id, "updated", null, now, ct);
        var dto = ToListDto(entity);
        await TickleAsync(coupleId, HubMethods.ListChanged, entity.Id, ct);
        return ServiceResult<SharedListDto>.Ok(dto);
    }

    public async Task<ServiceResult<SharedListDto>> DeleteListAsync(
        Guid coupleId, Guid actorId, Guid id, CancellationToken ct = default)
    {
        var entity = await db.SharedLists.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId && x.DeletedAt == null, ct);
        if (entity is null) return ServiceResult<SharedListDto>.Fail(ProblemCodes.NotFound, "Список не найден.");
        var now = DateTimeOffset.UtcNow;
        entity.DeletedAt = now;
        entity.UpdatedAt = now;
        entity.Version = LwwRules.NextVersion(entity.Version);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.SharedList,
            entity.Id, SyncOperation.Delete, entity.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "shared_list", entity.Id, "deleted", null, now, ct);
        await TickleAsync(coupleId, HubMethods.ListChanged, entity.Id, ct);
        return ServiceResult<SharedListDto>.Ok(ToListDto(entity));
    }

    public async Task<ServiceResult<SharedListItemDto>> AddItemAsync(
        Guid coupleId, Guid actorId, Guid listId, SharedListItemCreateDto request, CancellationToken ct = default)
    {
        var list = await db.SharedLists.FirstOrDefaultAsync(x => x.Id == listId && x.CoupleId == coupleId && x.DeletedAt == null, ct);
        if (list is null) return ServiceResult<SharedListItemDto>.Fail(ProblemCodes.NotFound, "Список не найден.");
        var existing = await db.SharedListItems.FirstOrDefaultAsync(
            x => x.ListId == listId && x.ClientGuid == request.ClientGuid, ct);
        if (existing is not null) return ServiceResult<SharedListItemDto>.Ok(ToItemDto(existing));

        var now = DateTimeOffset.UtcNow;
        var entity = new SharedListItem
        {
            Id = Guid.NewGuid(),
            ListId = listId,
            Text = request.Text.Trim(),
            Position = request.Position,
            ClientGuid = request.ClientGuid,
            Version = 1,
            CreatedAt = now
        };
        db.SharedListItems.Add(entity);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.SharedListItem,
            entity.Id, SyncOperation.Upsert, entity.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "shared_list_item", entity.Id, "created", null, now, ct);
        var dto = ToItemDto(entity);
        await TickleAsync(coupleId, HubMethods.ListChanged, listId, ct);
        return ServiceResult<SharedListItemDto>.Ok(dto);
    }

    public async Task<ServiceResult<SharedListItemDto>> UpdateItemAsync(
        Guid coupleId, Guid actorId, Guid listId, Guid itemId, SharedListItemUpdateDto request, CancellationToken ct = default)
    {
        var list = await db.SharedLists.FirstOrDefaultAsync(x => x.Id == listId && x.CoupleId == coupleId, ct);
        if (list is null) return ServiceResult<SharedListItemDto>.Fail(ProblemCodes.NotFound, "Список не найден.");
        var entity = await db.SharedListItems.FirstOrDefaultAsync(
            x => x.Id == itemId && x.ListId == listId && x.DeletedAt == null, ct);
        if (entity is null) return ServiceResult<SharedListItemDto>.Fail(ProblemCodes.NotFound, "Пункт не найден.");
        if (request.BaseVersion != entity.Version)
            return ServiceResult<SharedListItemDto>.Fail(ProblemCodes.ConflictVersion,
                $"Версия устарела: ожидалась {request.BaseVersion}, актуальна {entity.Version}.");

        if (request.Text is not null) entity.Text = request.Text.Trim();
        if (request.Position is not null) entity.Position = request.Position.Value;
        if (request.Checked is not null)
        {
            entity.Checked = request.Checked.Value;
            entity.CheckedBy = request.Checked.Value ? actorId : null;
        }
        var now = DateTimeOffset.UtcNow;
        entity.Version = LwwRules.NextVersion(entity.Version);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.SharedListItem,
            entity.Id, SyncOperation.Upsert, entity.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "shared_list_item", entity.Id, "updated", null, now, ct);
        var dto = ToItemDto(entity);
        await TickleAsync(coupleId, HubMethods.ListChanged, listId, ct);
        return ServiceResult<SharedListItemDto>.Ok(dto);
    }

    public async Task<ServiceResult<SharedListItemDto>> DeleteItemAsync(
        Guid coupleId, Guid actorId, Guid listId, Guid itemId, CancellationToken ct = default)
    {
        var list = await db.SharedLists.FirstOrDefaultAsync(x => x.Id == listId && x.CoupleId == coupleId, ct);
        if (list is null) return ServiceResult<SharedListItemDto>.Fail(ProblemCodes.NotFound, "Список не найден.");
        var entity = await db.SharedListItems.FirstOrDefaultAsync(
            x => x.Id == itemId && x.ListId == listId && x.DeletedAt == null, ct);
        if (entity is null) return ServiceResult<SharedListItemDto>.Fail(ProblemCodes.NotFound, "Пункт не найден.");
        var now = DateTimeOffset.UtcNow;
        entity.DeletedAt = now;
        entity.Version = LwwRules.NextVersion(entity.Version);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.SharedListItem,
            entity.Id, SyncOperation.Delete, entity.Version, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "shared_list_item", entity.Id, "deleted", null, now, ct);
        await TickleAsync(coupleId, HubMethods.ListChanged, listId, ct);
        return ServiceResult<SharedListItemDto>.Ok(ToItemDto(entity));
    }

    // ── Годовщины-countdown ───────────────────────────────────────────────────

    /// <summary>
    /// Ближайшие ежегодные даты из событий с FREQ=YEARLY (годовщины/дни рождения),
    /// отсортированные по количеству дней до события. События не имеют статуса выполнения.
    /// </summary>
    public async Task<IReadOnlyList<AnniversaryCountdownDto>> GetCountdownAsync(Guid coupleId, CancellationToken ct = default)
    {
        var events = await db.Events
            .Where(x => x.CoupleId == coupleId && x.DeletedAt == null
                && x.Rrule != null && x.Rrule.Contains("FREQ=YEARLY"))
            .ToListAsync(ct);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return events.Select(e =>
        {
            var original = DateOnly.FromDateTime(e.StartAt.UtcDateTime);
            var (next, years, days) = CoupleFeatureRules.NextOccurrence(original, today);
            return new AnniversaryCountdownDto(e.Id, e.Title, original.Month, original.Day,
                UtcDayStart(next), days, years);
        })
        .OrderBy(x => x.DaysUntil).ThenBy(x => x.Title)
        .Take(20).ToList();
    }

    // ── Объятия ───────────────────────────────────────────────────────────────

    public async Task<ServiceResult<HugDto>> SendHugAsync(
        Guid coupleId, Guid actorId, HugCreateDto request, CancellationToken ct = default)
    {
        var existing = await db.Hugs.FirstOrDefaultAsync(
            x => x.CoupleId == coupleId && x.ClientGuid == request.ClientGuid, ct);
        if (existing is not null) return ServiceResult<HugDto>.Ok(ToHugDto(existing));

        var now = DateTimeOffset.UtcNow;
        var entity = new Hug
        {
            Id = Guid.NewGuid(),
            CoupleId = coupleId,
            SenderId = actorId,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            ClientGuid = request.ClientGuid,
            CreatedAt = now
        };
        db.Hugs.Add(entity);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Hug,
            entity.Id, SyncOperation.Upsert, 1, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "hug", entity.Id, "sent", null, now, ct);
        var dto = ToHugDto(entity);
        await TickleAsync(coupleId, HubMethods.HugReceived, entity.Id, ct);
        await TickleAsync(coupleId, HubMethods.StreakChanged, entity.Id, ct);
        await DuetHub.NotifyPartnerAsync(hub, coupleId, NotificationKinds.Hug, actorId, ct);
        return ServiceResult<HugDto>.Ok(dto);
    }

    public async Task<HugStatsDto> GetHugStatsAsync(Guid coupleId, Guid actorId, CancellationToken ct = default)
    {
        var hugs = await db.Hugs.Where(x => x.CoupleId == coupleId).OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        var last = hugs.FirstOrDefault();
        return new HugStatsDto(
            hugs.Count,
            hugs.Count(x => x.SenderId == actorId),
            hugs.Count(x => x.SenderId != actorId),
            last?.CreatedAt,
            last?.SenderId);
    }

    // ── Стрики ────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<StreakDto>> GetStreaksAsync(Guid coupleId, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var from = UtcDayStart(today.AddDays(-400));

        var hugDates = await db.Hugs.Where(x => x.CoupleId == coupleId && x.CreatedAt >= from)
            .Select(x => x.CreatedAt).ToListAsync(ct);
        var messageDates = await db.Messages.Where(x => x.CoupleId == coupleId && x.CreatedAt >= from)
            .Select(x => x.CreatedAt).ToListAsync(ct);
        var jointDates = await db.TaskAssignees
            .Where(x => x.CompletedAt != null && x.CompletedAt >= from
                && db.Tasks.Any(t => t.Id == x.TaskId && t.CoupleId == coupleId
                    && t.AssigneeMode == AssigneeMode.Joint && t.DeletedAt == null))
            .Select(x => x.CompletedAt!.Value).ToListAsync(ct);

        return BuildStreaks(new Dictionary<string, IReadOnlyList<DateTimeOffset>>
        {
            ["hugs"] = hugDates,
            ["messages"] = messageDates,
            ["joint_tasks"] = jointDates
        }, today);
    }

    /// <summary>Чистое вычисление стриков по трём типам активности (UTC-даты).</summary>
    public static IReadOnlyList<StreakDto> BuildStreaks(
        IReadOnlyDictionary<string, IReadOnlyList<DateTimeOffset>> activity, DateOnly today)
    {
        var result = new List<StreakDto>();
        foreach (var (kind, timestamps) in activity)
        {
            var (current, best) = CoupleFeatureRules.ComputeStreak(
                timestamps.Select(t => DateOnly.FromDateTime(t.UtcDateTime)), today);
            result.Add(new StreakDto(kind, current, best, timestamps.OrderByDescending(x => x).FirstOrDefault()));
        }
        return result;
    }

    // ── Недельный дайджест ────────────────────────────────────────────────────

    public async Task<WeeklyDigestDto?> GetCurrentDigestAsync(Guid coupleId, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monday = today.AddDays(-((int)today.DayOfWeek + 6) % 7);
        return await GenerateDigestAsync(coupleId, UtcDayStart(monday), ct, publish: false);
    }

    public async Task<IReadOnlyList<WeeklyDigestDto>> GetDigestHistoryAsync(Guid coupleId, CancellationToken ct = default) =>
        (await db.WeeklyDigests.Where(x => x.CoupleId == coupleId)
            .OrderByDescending(x => x.WeekStart).Take(12).ToListAsync(ct))
        .Select(ToDigestDto).ToList();

    /// <summary>Считает и сохраняет дайджест за неделю; только счётчики, без контента.</summary>
    public async Task<WeeklyDigestDto> GenerateDigestAsync(
        Guid coupleId, DateTimeOffset weekStart, CancellationToken ct = default, bool publish = true)
    {
        var start = new DateTimeOffset(weekStart.UtcDateTime.Date, TimeSpan.Zero);
        var end = start.AddDays(7);
        var existing = await db.WeeklyDigests.FirstOrDefaultAsync(
            x => x.CoupleId == coupleId && x.WeekStart == start, ct);

        var messages = await db.Messages.Where(x => x.CoupleId == coupleId && x.CreatedAt >= start && x.CreatedAt < end)
            .Select(x => x.CreatedAt).ToListAsync(ct);
        var completed = await db.TaskAssignees
            .Where(x => x.CompletedAt != null && x.CompletedAt >= start && x.CompletedAt < end
                && db.Tasks.Any(t => t.Id == x.TaskId && t.CoupleId == coupleId))
            .Select(x => x.CompletedAt!.Value).ToListAsync(ct);
        var hugs = await db.Hugs.Where(x => x.CoupleId == coupleId && x.CreatedAt >= start && x.CreatedAt < end)
            .Select(x => x.CreatedAt).ToListAsync(ct);

        var activeDays = messages.Concat(completed).Concat(hugs)
            .Select(t => DateOnly.FromDateTime(t.UtcDateTime)).Distinct().Count();
        var highlight = activeDays == 0
            ? "Тихая неделя — самое время обняться ♡"
            : $"Вместе {activeDays} дн. · {hugs.Count} объятий · {completed.Count} выполненных задач ♡";

        var now = DateTimeOffset.UtcNow;
        if (existing is null)
        {
            existing = new WeeklyDigest
            {
                Id = Guid.NewGuid(),
                CoupleId = coupleId,
                WeekStart = start,
                MessageCount = messages.Count,
                TaskCompletedCount = completed.Count,
                HugCount = hugs.Count,
                ActiveDays = activeDays,
                Highlight = highlight,
                CreatedAt = now
            };
            db.WeeklyDigests.Add(existing);
            await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.WeeklyDigest,
                existing.Id, SyncOperation.Upsert, 1, now, ct);
        }
        else
        {
            existing.MessageCount = messages.Count;
            existing.TaskCompletedCount = completed.Count;
            existing.HugCount = hugs.Count;
            existing.ActiveDays = activeDays;
            existing.Highlight = highlight;
            await db.SaveChangesAsync(ct);
        }

        var dto = ToDigestDto(existing);
        if (publish) await TickleAsync(coupleId, HubMethods.DigestReady, existing.Id, ct);
        return dto;
    }

    // ── «Капсула года» ────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<YearCapsuleSummaryDto>> ListCapsulesAsync(Guid coupleId, CancellationToken ct = default) =>
        (await db.YearCapsules.Where(x => x.CoupleId == coupleId)
            .OrderByDescending(x => x.CreatedAt).ToListAsync(ct))
        .Select(ToCapsuleSummaryDto).ToList();

    public async Task<ServiceResult<YearCapsuleDto>> CreateCapsuleAsync(
        Guid coupleId, Guid actorId, YearCapsuleCreateDto request, CancellationToken ct = default)
    {
        if (request.EncryptedArchive is null || request.EncryptedArchive.Length < 28)
            return ServiceResult<YearCapsuleDto>.Fail(ProblemCodes.ValidationFailed,
                "Зашифрованный архив отсутствует или слишком мал.");
        var sha = Convert.ToHexString(await SHA256.HashDataAsync(new MemoryStream(request.EncryptedArchive), ct));
        if (!string.Equals(sha, request.Sha256, StringComparison.OrdinalIgnoreCase))
            return ServiceResult<YearCapsuleDto>.Fail(ProblemCodes.ValidationFailed,
                "SHA-256 архива не совпадает.");

        var now = DateTimeOffset.UtcNow;
        var entity = new YearCapsule
        {
            Id = Guid.NewGuid(),
            CoupleId = coupleId,
            Year = request.Year,
            EncryptedArchive = request.EncryptedArchive,
            Sha256 = sha,
            SizeBytes = request.EncryptedArchive.Length,
            CreatedBy = actorId,
            CreatedAt = now
        };
        db.YearCapsules.Add(entity);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.YearCapsule,
            entity.Id, SyncOperation.Upsert, 1, now, ct);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "year_capsule", entity.Id, "created",
            new Dictionary<string, string> { ["year"] = request.Year.ToString(), ["size"] = entity.SizeBytes.ToString() }, now, ct);
        var dto = ToCapsuleDto(entity);
        await TickleAsync(coupleId, HubMethods.CapsuleChanged, entity.Id, ct);
        return ServiceResult<YearCapsuleDto>.Ok(dto);
    }

    public async Task<ServiceResult<YearCapsuleDto>> GetCapsuleAsync(Guid coupleId, Guid id, CancellationToken ct = default)
    {
        var entity = await db.YearCapsules.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        return entity is null
            ? ServiceResult<YearCapsuleDto>.Fail(ProblemCodes.NotFound, "Капсула не найдена.")
            : ServiceResult<YearCapsuleDto>.Ok(ToCapsuleDto(entity));
    }

    /// <summary>
    /// Опциональная очистка горячего хранилища за год капсулы: сообщения и медиафайлы
    /// удаляются только после явного подтверждения и проверки SHA-256 архива.
    /// Планировщик (задачи/события) и сама капсула сохраняются.
    /// </summary>
    public async Task<ServiceResult<YearCapsuleSummaryDto>> PurgeHotAsync(
        Guid coupleId, Guid actorId, Guid id, bool confirm, CancellationToken ct = default)
    {
        var capsule = await db.YearCapsules.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        if (capsule is null) return ServiceResult<YearCapsuleSummaryDto>.Fail(ProblemCodes.NotFound, "Капсула не найдена.");
        if (!confirm)
            return ServiceResult<YearCapsuleSummaryDto>.Fail(ProblemCodes.ValidationFailed,
                "Требуется явное подтверждение очистки горячего хранилища.");
        if (capsule.HotPurgedAt is not null)
            return ServiceResult<YearCapsuleSummaryDto>.Ok(ToCapsuleSummaryDto(capsule));

        var archiveSha = Convert.ToHexString(await SHA256.HashDataAsync(new MemoryStream(capsule.EncryptedArchive), ct));
        if (archiveSha != capsule.Sha256)
            return ServiceResult<YearCapsuleSummaryDto>.Fail(ProblemCodes.ConflictVersion,
                "SHA-256 капсулы не совпадает — очистка отменена.");

        var start = new DateTimeOffset(capsule.Year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var end = new DateTimeOffset(capsule.Year + 1, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var msgIds = await db.Messages
            .Where(x => x.CoupleId == coupleId && x.CreatedAt >= start && x.CreatedAt < end)
            .Select(x => x.Id).ToListAsync(ct);
        var atts = await db.Attachments
            .Where(x => x.CoupleId == coupleId && x.CreatedAt >= start && x.CreatedAt < end)
            .ToListAsync(ct);

        if (msgIds.Count > 0)
            await db.Messages.Where(x => msgIds.Contains(x.Id)).ExecuteDeleteAsync(ct);
        if (atts.Count > 0)
            await db.Attachments.Where(x => atts.Select(a => a.Id).Contains(x.Id)).ExecuteDeleteAsync(ct);

        foreach (var att in atts)
        {
            TryDeleteFile(att.Path);
            if (att.ThumbPath is not null) TryDeleteFile(att.ThumbPath);
        }

        capsule.HotPurgedAt = DateTimeOffset.UtcNow;
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, actorId, "year_capsule", capsule.Id, "hot_purged",
            new Dictionary<string, string> { ["year"] = capsule.Year.ToString(), ["messages"] = msgIds.Count.ToString(), ["files"] = atts.Count.ToString() },
            capsule.HotPurgedAt.Value, ct);
        await TickleAsync(coupleId, HubMethods.CapsuleChanged, capsule.Id, ct);
        return ServiceResult<YearCapsuleSummaryDto>.Ok(ToCapsuleSummaryDto(capsule));
    }

    private void TryDeleteFile(string relativeOrAbsolute)
    {
        try
        {
            var path = Path.IsPathRooted(relativeOrAbsolute)
                ? relativeOrAbsolute
                : Path.Combine(storage.Value.OriginalsPath, relativeOrAbsolute);
            var full = Path.GetFullPath(path);
            var root = Path.GetFullPath(storage.Value.OriginalsPath);
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return;
            if (File.Exists(full)) File.Delete(full);
        }
        catch (IOException) { /* сирота удалится ночной задачей */ }
    }

    private static SharedListDto ToListDto(SharedList e) =>
        new(e.Id, e.CoupleId, e.Title, e.Emoji, e.Color, e.Version, e.CreatedAt, e.UpdatedAt, e.DeletedAt);
    private static SharedListItemDto ToItemDto(SharedListItem e) =>
        new(e.Id, e.ListId, e.Text, e.Checked, e.CheckedBy, e.Position, e.ClientGuid, e.Version, e.CreatedAt, e.DeletedAt);
    private static HugDto ToHugDto(Hug e) => new(e.Id, e.CoupleId, e.SenderId, e.Note, e.CreatedAt);
    private static WeeklyDigestDto ToDigestDto(WeeklyDigest e) =>
        new(e.Id, e.CoupleId, e.WeekStart, e.MessageCount, e.TaskCompletedCount, e.HugCount, e.ActiveDays, e.Highlight, e.CreatedAt);
    private static YearCapsuleSummaryDto ToCapsuleSummaryDto(YearCapsule e) =>
        new(e.Id, e.CoupleId, e.Year, e.Sha256, e.SizeBytes, e.CreatedBy, e.CreatedAt, e.HotPurgedAt);
    private static YearCapsuleDto ToCapsuleDto(YearCapsule e) =>
        new(e.Id, e.CoupleId, e.Year, e.EncryptedArchive, e.Sha256, e.SizeBytes, e.CreatedBy, e.CreatedAt, e.HotPurgedAt);
}


using Duet.Server.Common;
using Duet.Server.Data;
using Duet.Server.Data.Entities;
using Duet.Server.Hubs;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using MessageEntity = Duet.Server.Data.Entities.Message;

namespace Duet.Server.Chat;

/// <summary>Чат пары: сообщения, реакции, персональные закрепления, прочтение и FTS-поиск.</summary>
public sealed class ChatService(DuetDbContext db, IHubContext<DuetHub> hub)
{
    public async Task<PagedResult<MessageDto>> ListAsync(
        Guid coupleId, Guid userId, string? cursor, int limit, CancellationToken ct = default)
    {
        var query = db.Messages.Where(x => x.CoupleId == coupleId && x.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(cursor) && CursorCodec.TryDecode(cursor, out var time, out _))
            query = query.Where(x => x.CreatedAt < time);

        var items = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Take(Math.Clamp(limit, 1, 200) + 1).ToListAsync(ct);
        var hasMore = items.Count > limit;
        var page = hasMore ? items.Take(limit).ToList() : items;
        var dtos = await ToDtosAsync(page, userId, ct);
        var next = hasMore && page.Count > 0
            ? CursorCodec.Encode(page[^1].CreatedAt, page[^1].Id) : null;
        return new PagedResult<MessageDto>(dtos, next, hasMore);
    }

    public async Task<PagedResult<MessageDto>> SearchAsync(
        Guid coupleId, Guid userId, string query, int limit, CancellationToken ct = default)
    {
        var term = query.Trim();
        if (term.Length < 2 || term.Length > 200)
            return new PagedResult<MessageDto>([], null, false);

        List<MessageEntity> items;
        if (db.Database.IsNpgsql())
        {
            var ids = await db.Database.SqlQuery<Guid>(
                    $"""
                     SELECT id FROM messages
                     WHERE couple_id = {coupleId} AND deleted_at IS NULL
                       AND to_tsvector('simple', coalesce(body, '')) @@ websearch_to_tsquery('simple', {term})
                     ORDER BY created_at DESC, id DESC
                     LIMIT {Math.Clamp(limit, 1, 100)}
                     """)
                .ToListAsync(ct);
            items = await db.Messages.Where(x => ids.Contains(x.Id))
                .OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        }
        else
        {
            items = await db.Messages
                .Where(x => x.CoupleId == coupleId && x.DeletedAt == null && x.Body != null
                    && x.Body.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.CreatedAt).Take(Math.Clamp(limit, 1, 100)).ToListAsync(ct);
        }
        return new PagedResult<MessageDto>(await ToDtosAsync(items, userId, ct), null, false);
    }

    public async Task<ServiceResult<MessageDto>> SendAsync(
        Guid coupleId, Guid senderId, MessageUpsertDto request, CancellationToken ct = default)
    {
        if (request.ClientGuid == Guid.Empty)
            return ServiceResult<MessageDto>.Fail(ProblemCodes.ValidationFailed, "client_guid обязателен.");
        var existing = await db.Messages.FirstOrDefaultAsync(
            x => x.CoupleId == coupleId && x.SenderId == senderId && x.ClientGuid == request.ClientGuid, ct);
        if (existing is not null)
            return ServiceResult<MessageDto>.Ok((await ToDtosAsync([existing], senderId, ct))[0]);

        if (request.Kind == MessageKind.Text && string.IsNullOrWhiteSpace(request.Body))
            return ServiceResult<MessageDto>.Fail(ProblemCodes.ValidationFailed, "Текст сообщения не может быть пустым.");
        if (request.Body is { Length: > 8000 })
            return ServiceResult<MessageDto>.Fail(ProblemCodes.ValidationFailed, "Сообщение слишком длинное (максимум 8000 символов).");

        if (request.AttachmentId is { } attachmentId
            && !await db.Attachments.AnyAsync(x => x.Id == attachmentId && x.CoupleId == coupleId && x.DeletedAt == null, ct))
            return ServiceResult<MessageDto>.Fail(ProblemCodes.NotFound, "Вложение не найдено в этой паре.");
        if (request.ReplyToId is { } replyId
            && !await db.Messages.AnyAsync(x => x.Id == replyId && x.CoupleId == coupleId && x.DeletedAt == null, ct))
            return ServiceResult<MessageDto>.Fail(ProblemCodes.NotFound, "Ответ на неизвестное сообщение.");

        var now = DateTimeOffset.UtcNow;
        var entity = new MessageEntity
        {
            Id = Guid.NewGuid(),
            CoupleId = coupleId,
            SenderId = senderId,
            ClientGuid = request.ClientGuid,
            Kind = request.Kind,
            Body = request.Body?.Trim(),
            AttachmentId = request.AttachmentId,
            ReplyToId = request.ReplyToId,
            Version = 1,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Messages.Add(entity);
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, senderId, "Message", entity.Id, "created",
            new Dictionary<string, string> { ["kind"] = request.Kind.ToString(), ["length"] = (entity.Body?.Length ?? 0).ToString() },
            now, ct);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Message, entity.Id,
            SyncOperation.Upsert, 1, now, ct);

        var dto = (await ToDtosAsync([entity], senderId, ct))[0];
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(HubMethods.MessageReceived, dto, ct);
        await DuetHub.NotifyPartnerAsync(hub, coupleId, NotificationKinds.Message, senderId, ct);
        return ServiceResult<MessageDto>.Ok(dto);
    }

    public async Task<ServiceResult<MessageDto>> EditAsync(
        Guid coupleId, Guid userId, Guid id, MessageEditDto request, CancellationToken ct = default)
    {
        var entity = await db.Messages.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        if (entity is null || entity.DeletedAt is not null)
            return ServiceResult<MessageDto>.Fail(ProblemCodes.NotFound, "Сообщение не найдено.");
        if (entity.SenderId != userId)
            return ServiceResult<MessageDto>.Fail(ProblemCodes.Forbidden, "Редактировать можно только свои сообщения.");
        if (entity.Kind != MessageKind.Text)
            return ServiceResult<MessageDto>.Fail(ProblemCodes.ValidationFailed, "Можно редактировать только текстовые сообщения.");
        if (string.IsNullOrWhiteSpace(request.Body) || request.Body.Length > 8000)
            return ServiceResult<MessageDto>.Fail(ProblemCodes.ValidationFailed, "Некорректный текст сообщения.");
        if (entity.Version != request.BaseVersion)
            return ServiceResult<MessageDto>.Fail(ProblemCodes.ConflictVersion, "Сообщение изменено concurrently.");

        var now = DateTimeOffset.UtcNow;
        entity.Body = request.Body.Trim();
        entity.EditedAt = now;
        entity.UpdatedAt = now;
        entity.Version++;
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, userId, "Message", id, "edited",
            new Dictionary<string, string> { ["length"] = entity.Body.Length.ToString(), ["version"] = entity.Version.ToString() },
            now, ct);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Message, id,
            SyncOperation.Upsert, entity.Version, now, ct);

        var dto = (await ToDtosAsync([entity], userId, ct))[0];
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(HubMethods.MessageEdited, dto, ct);
        return ServiceResult<MessageDto>.Ok(dto);
    }

    public async Task<ServiceResult<MessageDto>> DeleteAsync(
        Guid coupleId, Guid userId, Guid id, CancellationToken ct = default)
    {
        var entity = await db.Messages.FirstOrDefaultAsync(x => x.Id == id && x.CoupleId == coupleId, ct);
        if (entity is null || entity.DeletedAt is not null)
            return ServiceResult<MessageDto>.Fail(ProblemCodes.NotFound, "Сообщение не найдено.");
        if (entity.SenderId != userId)
            return ServiceResult<MessageDto>.Fail(ProblemCodes.Forbidden, "Удалить можно только своё сообщение.");

        var now = DateTimeOffset.UtcNow;
        entity.DeletedAt = now;
        entity.Body = null;
        entity.AttachmentId = null;
        entity.UpdatedAt = now;
        entity.Version++;
        await AuditAndChangeLogWriter.AuditAsync(db, coupleId, userId, "Message", id, "deleted", null, now, ct);
        await AuditAndChangeLogWriter.AppendChangeAsync(db, coupleId, SyncEntityType.Message, id,
            SyncOperation.Upsert, entity.Version, now, ct);

        var dto = (await ToDtosAsync([entity], userId, ct))[0];
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(
            HubMethods.MessageDeleted, new MessageDeletedEvent(id, now), ct);
        return ServiceResult<MessageDto>.Ok(dto);
    }

    public async Task<ServiceResult<IReadOnlyList<ReactionDto>>> SetReactionAsync(
        Guid coupleId, Guid userId, Guid messageId, string emoji, CancellationToken ct = default)
    {
        if (!await db.Messages.AnyAsync(x => x.Id == messageId && x.CoupleId == coupleId && x.DeletedAt == null, ct))
            return ServiceResult<IReadOnlyList<ReactionDto>>.Fail(ProblemCodes.NotFound, "Сообщение не найдено.");
        if (string.IsNullOrWhiteSpace(emoji) || emoji.Length > 16)
            return ServiceResult<IReadOnlyList<ReactionDto>>.Fail(ProblemCodes.ValidationFailed, "Некорректный эмодзи.");

        var mine = await db.Reactions.Where(x => x.MessageId == messageId && x.UserId == userId).ToListAsync(ct);
        db.Reactions.RemoveRange(mine);
        if (!mine.Any(x => x.Emoji == emoji))
            db.Reactions.Add(new Reaction
            {
                Id = Guid.NewGuid(), MessageId = messageId, UserId = userId,
                Emoji = emoji.Trim(), CreatedAt = DateTimeOffset.UtcNow
            });
        await db.SaveChangesAsync(ct);

        var reactions = await LoadReactionsAsync([messageId], ct);
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(
            HubMethods.ReactionChanged, new ReactionChangedEvent(messageId, reactions.GetValueOrDefault(messageId) ?? []), ct);
        return ServiceResult<IReadOnlyList<ReactionDto>>.Ok(reactions.GetValueOrDefault(messageId) ?? []);
    }

    public async Task<ReadReceiptDto> SetReadAsync(
        Guid coupleId, Guid userId, ChatReadRequest request, CancellationToken ct = default)
    {
        if (request.LastReadMessageId is { } id
            && !await db.Messages.AnyAsync(x => x.Id == id && x.CoupleId == coupleId, ct))
            request = new ChatReadRequest(null);

        var now = DateTimeOffset.UtcNow;
        var row = await db.ChatReads.FirstOrDefaultAsync(x => x.CoupleId == coupleId && x.UserId == userId, ct);
        if (row is null)
        {
            row = new ChatRead { CoupleId = coupleId, UserId = userId };
            db.ChatReads.Add(row);
        }
        row.LastReadMessageId = request.LastReadMessageId;
        row.LastReadAt = now;
        await db.SaveChangesAsync(ct);

        var dto = new ReadReceiptDto(userId, row.LastReadMessageId, now);
        await hub.Clients.Group(DuetHub.Group(coupleId)).SendAsync(HubMethods.ReadReceipt, dto, ct);
        return dto;
    }

    public async Task<bool> SetPinAsync(
        Guid coupleId, Guid userId, PinDto request, CancellationToken ct = default)
    {
        if (!await db.Messages.AnyAsync(x => x.Id == request.MessageId && x.CoupleId == coupleId && x.DeletedAt == null, ct))
            return false;
        var existing = await db.PinnedMessages.FirstOrDefaultAsync(
            x => x.MessageId == request.MessageId && x.UserId == userId, ct);
        if (request.IsPinned && existing is null)
            db.PinnedMessages.Add(new PinnedMessage
            {
                MessageId = request.MessageId, UserId = userId, CreatedAt = DateTimeOffset.UtcNow
            });
        else if (!request.IsPinned && existing is not null)
            db.PinnedMessages.Remove(existing);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task<List<MessageDto>> ToDtosAsync(
        IReadOnlyList<MessageEntity> messages, Guid userId, CancellationToken ct)
    {
        if (messages.Count == 0) return [];
        var ids = messages.Select(x => x.Id).ToArray();
        var reactions = await LoadReactionsAsync(ids, ct);
        var pins = await db.PinnedMessages
            .Where(x => x.UserId == userId && ids.Contains(x.MessageId))
            .Select(x => x.MessageId).ToHashSetAsync(ct);

        return messages.Select(x => new MessageDto(
            x.Id, x.CoupleId, x.SenderId, x.ClientGuid, x.Kind, x.Body, x.AttachmentId, x.ReplyToId,
            x.EditedAt, x.DeletedAt, x.Version, x.CreatedAt,
            reactions.GetValueOrDefault(x.Id), pins.Contains(x.Id))).ToList();
    }

    private async Task<Dictionary<Guid, IReadOnlyList<ReactionDto>>> LoadReactionsAsync(
        Guid[] messageIds, CancellationToken ct)
    {
        var rows = await db.Reactions.Where(x => messageIds.Contains(x.MessageId)).ToListAsync(ct);
        return rows.GroupBy(x => x.MessageId).ToDictionary(
            g => g.Key,
            g => (IReadOnlyList<ReactionDto>)g.GroupBy(r => r.Emoji)
                .Select(e => new ReactionDto(e.Key, e.Select(r => r.UserId).ToList())).ToList());
    }
}

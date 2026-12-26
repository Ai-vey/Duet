namespace Duet.Shared.Contracts;

/// <summary>Реакция на сообщение: один эмодзи от каждого участника пары.</summary>
public sealed record ReactionDto(string Emoji, IReadOnlyList<Guid> UserIds);

/// <summary>Сообщение чата. Тело не возвращается ни в одном admin API.</summary>
public sealed record MessageDto(
    Guid Id,
    Guid CoupleId,
    Guid SenderId,
    Guid ClientGuid,
    MessageKind Kind,
    string? Body,
    Guid? AttachmentId,
    Guid? ReplyToId,
    DateTimeOffset? EditedAt,
    DateTimeOffset? DeletedAt,
    long Version,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ReactionDto>? Reactions = null,
    bool IsPinned = false);

/// <summary>Создание сообщения; client_guid защищает от повторной отправки при оффлайн-синхронизации.</summary>
public sealed record MessageUpsertDto(
    Guid ClientGuid,
    MessageKind Kind,
    string? Body,
    Guid? AttachmentId,
    Guid? ReplyToId);

/// <summary>Редактирование текста сообщения.</summary>
public sealed record MessageEditDto(string Body, long BaseVersion);

/// <summary>Установка или снятие реакции.</summary>
public sealed record ReactionUpsertDto(string Emoji);

/// <summary>Отметка прочтения: последнее прочитанное сообщение конкретного пользователя.</summary>
public sealed record ReadReceiptDto(
    Guid UserId,
    Guid? LastReadMessageId,
    DateTimeOffset LastReadAt);

/// <summary>Обновление last_read для текущего пользователя.</summary>
public sealed record ChatReadRequest(Guid? LastReadMessageId);

/// <summary>Закрепление сообщения для текущего пользователя.</summary>
public sealed record PinDto(Guid MessageId, bool IsPinned);

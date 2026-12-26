namespace Duet.Shared.Contracts;

/// <summary>Общий список (покупки / вишлист) пары.</summary>
public sealed record SharedListDto(
    Guid Id,
    Guid CoupleId,
    string Title,
    string Emoji,
    string Color,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt = null);

/// <summary>Создание или обновление общего списка (LWW по baseVersion).</summary>
public sealed record SharedListUpsertDto(
    string Title,
    string Emoji,
    string Color,
    long? BaseVersion = null);

/// <summary>Пункт общего списка; client_guid защищает от дублей при оффлайн-повторе.</summary>
public sealed record SharedListItemDto(
    Guid Id,
    Guid ListId,
    string Text,
    bool Checked,
    Guid? CheckedBy,
    int Position,
    Guid ClientGuid,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DeletedAt = null);

/// <summary>Добавление пункта в общий список.</summary>
public sealed record SharedListItemCreateDto(
    Guid ClientGuid,
    string Text,
    int Position = 0);

/// <summary>Изменение текста/позиции или отметка выполнения пункта.</summary>
public sealed record SharedListItemUpdateDto(
    string? Text,
    bool? Checked,
    int? Position,
    long BaseVersion);

/// <summary>Ближайшая годовщина, вычисленная из событий календаря с годовым повторением.</summary>
public sealed record AnniversaryCountdownDto(
    Guid EventId,
    string Title,
    int Month,
    int Day,
    DateTimeOffset NextOccurrence,
    int DaysUntil,
    int YearsCount);

/// <summary>Отправленное объятие (тикл партнёру, без контента).</summary>
public sealed record HugDto(
    Guid Id,
    Guid CoupleId,
    Guid SenderId,
    string? Note,
    DateTimeOffset CreatedAt);

/// <summary>Создание объятия; client_guid обеспечивает идемпотентность.</summary>
public sealed record HugCreateDto(Guid ClientGuid, string? Note = null);

/// <summary>Счётчики объятий и последнее объятие.</summary>
public sealed record HugStatsDto(
    long TotalCount,
    long SentByMe,
    long ReceivedFromPartner,
    DateTimeOffset? LastAt,
    Guid? LastSenderId);

/// <summary>Непрерывная серия дней по одному из типов активности пары.</summary>
public sealed record StreakDto(
    string Kind,
    int CurrentCount,
    int BestCount,
    DateTimeOffset? LastActivityAt);

/// <summary>Недельный дайджест: только счётчики, без текста сообщений и данных цикла.</summary>
public sealed record WeeklyDigestDto(
    Guid Id,
    Guid CoupleId,
    DateTimeOffset WeekStart,
    int MessageCount,
    int TaskCompletedCount,
    int HugCount,
    int ActiveDays,
    string? Highlight,
    DateTimeOffset CreatedAt);

/// <summary>Зашифрованный экспорт-архив года («капсула года»). Сервер хранит только ciphertext.</summary>
public sealed record YearCapsuleDto(
    Guid Id,
    Guid CoupleId,
    int Year,
    byte[] EncryptedArchive,
    string Sha256,
    long SizeBytes,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? HotPurgedAt = null);

/// <summary>Метаданные капсулы без самого архива (для списка).</summary>
public sealed record YearCapsuleSummaryDto(
    Guid Id,
    Guid CoupleId,
    int Year,
    string Sha256,
    long SizeBytes,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? HotPurgedAt = null);

/// <summary>Создание капсулы: архив уже зашифрован и сжат на клиенте (AES-256-GCM).</summary>
public sealed record YearCapsuleCreateDto(
    int Year,
    byte[] EncryptedArchive,
    string Sha256);

/// <summary>Подтверждение очистки горячего хранилища за год.</summary>
public sealed record CapsulePurgeRequestDto(bool Confirm);

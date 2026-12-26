namespace Duet.Shared.Contracts;

/// <summary>Имена методов хаба /hubs/duet. Клиентские события не несут содержимого FCM.</summary>
public static class HubMethods
{
    public const string MessageReceived = "MessageReceived";
    public const string MessageEdited = "MessageEdited";
    public const string MessageDeleted = "MessageDeleted";
    public const string ReactionChanged = "ReactionChanged";
    public const string Typing = "Typing";
    public const string PresenceChanged = "PresenceChanged";
    public const string ReadReceipt = "ReadReceipt";
    public const string TaskChanged = "TaskChanged";
    public const string EventChanged = "EventChanged";
    public const string CycleShareUpdated = "CycleShareUpdated";
    public const string QuotaWarning = "QuotaWarning";
    public const string ListChanged = "ListChanged";
    public const string AnniversaryChanged = "AnniversaryChanged";
    public const string HugReceived = "HugReceived";
    public const string StreakChanged = "StreakChanged";
    public const string DigestReady = "DigestReady";
    public const string CapsuleChanged = "CapsuleChanged";
    public const string ExpenseChanged = "ExpenseChanged";
    /// <summary>Уведомление партнёру: только тип события, без текста, заголовков и вложений.</summary>
    public const string PartnerNotification = "PartnerNotification";
}

/// <summary>Типы уведомлений партнёру (без контента).</summary>
public static class NotificationKinds
{
    public const string Message = "message";
    public const string Event = "event";
    public const string Hug = "hug";
}

/// <summary>Тикл об изменении парных фич; сами данные клиент подтягивает через API.</summary>
public sealed record CoupleFeatureChangedEvent(string EntityType, Guid EntityId, DateTimeOffset OccurredAt);

/// <summary>Data-only тикл для локального уведомления у партнёра.</summary>
public sealed record PartnerNotificationEvent(string Kind, Guid SenderId, DateTimeOffset OccurredAt);

/// <summary>Событие удаления сообщения для обоих участников пары.</summary>
public sealed record MessageDeletedEvent(Guid MessageId, DateTimeOffset DeletedAt);

/// <summary>Изменение реакций под сообщением.</summary>
public sealed record ReactionChangedEvent(Guid MessageId, IReadOnlyList<ReactionDto> Reactions);

/// <summary>Индикатор набора текста (не сохраняется в БД).</summary>
public sealed record TypingEvent(Guid UserId, bool IsTyping);

/// <summary>Изменение присутствия участника пары.</summary>
public sealed record PresenceChangedEvent(Guid UserId, bool IsOnline, DateTimeOffset? LastSeenAt);

/// <summary>Событие предупреждения о квоте (80% / 95%).</summary>
public sealed record QuotaWarningEvent(long UsedBytes, long QuotaBytes, bool UploadBlocked);

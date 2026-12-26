namespace Duet.Shared.Contracts;

/// <summary>SMART-состояние физического диска с медиа (smartctl).</summary>
public sealed record SmartDiskDto(
    string Model,
    string Serial,
    int ReallocatedSectors,
    int PendingSectors,
    int UncorrectableSectors,
    long PowerOnHours,
    long LoadUnloadCycles,
    bool Alert);

/// <summary>Дашборд админки: только метрики и счётчики, без контента сообщений и данных цикла.</summary>
public sealed record AdminDashboardDto(
    int OnlineUsers,
    IReadOnlyDictionary<string, long> Counts,
    long DbSizeBytes,
    double DeadTuplePct,
    long MediaBytes,
    long MediaGrowthWeekBytes,
    long MediaQuotaBytes,
    SmartDiskDto? Smart);

/// <summary>Строка списка пользователей для админки.</summary>
public sealed record AdminUserDto(
    Guid Id,
    string Login,
    string DisplayName,
    UserRole Role,
    Guid? CoupleId,
    DateTimeOffset? LastSeenAt,
    bool Locked);

/// <summary>Активная сессия (refresh-токен / устройство), доступная для отзыва.</summary>
public sealed record AdminSessionDto(
    Guid TokenId,
    Guid UserId,
    string Login,
    Guid DeviceId,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? LastUsedAt);

/// <summary>Метаданные файла в storage-браузере: без превью и без содержимого.</summary>
public sealed record AdminStorageItemDto(
    Guid Id,
    Guid CoupleId,
    Guid UploaderId,
    string Path,
    string Mime,
    long SizeBytes,
    byte[] Sha256,
    string Status,
    DateTimeOffset CreatedAt);

/// <summary>Использование квоты по паре для админки.</summary>
public sealed record AdminCoupleQuotaDto(
    Guid CoupleId,
    CoupleStatus Status,
    long UsedBytes,
    long QuotaBytes,
    double UsedPercent,
    bool Warning,
    bool Blocked);

/// <summary>Изменение квоты пары на медиа.</summary>
public sealed record AdminQuotaUpdateDto(long MediaQuotaBytes);

/// <summary>Настройка расписания ночного бэкапа.</summary>
public sealed record AdminBackupScheduleDto(bool Enabled, int HourUtc);

/// <summary>Строка лога для админки: в аудит не попадает содержимое сообщений и данные цикла.</summary>
public sealed record AdminLogDto(
    long Id,
    DateTimeOffset OccurredAt,
    string Level,
    string Message);

/// <summary>Data-only tickle для broadcast-push: текст уведомления формируется на клиенте.</summary>
public sealed record AdminBroadcastPushRequest(string Reason = "admin_broadcast");

/// <summary>Ответ сброса пароля с обязательным предупреждением о потере данных цикла.</summary>
public sealed record AdminResetPasswordResult(
    string TemporaryPassword,
    string Warning);

namespace Duet.Shared.Contracts;

/// <summary>Инициализация чанковой resumable-загрузки.</summary>
public sealed record UploadInitRequest(
    AttachmentKind Kind,
    string Mime,
    long SizeBytes,
    string? FileName,
    byte[]? ExpectedSha256 = null);

/// <summary>Состояние сессии загрузки: уже принятые части позволяют продолжить с них.</summary>
public sealed record UploadInitResult(
    Guid UploadId,
    int ChunkSize,
    int TotalParts,
    IReadOnlyList<int> ReceivedParts);

/// <summary>Метаданные файла на диске; само содержимое в БД не хранится.</summary>
public sealed record AttachmentDto(
    Guid Id,
    Guid CoupleId,
    Guid UploaderId,
    AttachmentKind Kind,
    string Mime,
    long SizeBytes,
    byte[] Sha256,
    int? DurationMs,
    int? Width,
    int? Height,
    bool HasThumbnail,
    DateTimeOffset CreatedAt);

/// <summary>Состояние загрузки для опроса при возобновлении.</summary>
public sealed record UploadStatusDto(
    Guid UploadId,
    string Status,
    IReadOnlyList<int> ReceivedParts,
    DateTimeOffset ExpiresAt,
    AttachmentDto? Attachment = null);

/// <summary>Предупреждение о приближении к квоте и блокировке загрузки.</summary>
public sealed record QuotaStatusDto(
    long UsedBytes,
    long QuotaBytes,
    bool Warning,
    bool UploadBlocked);

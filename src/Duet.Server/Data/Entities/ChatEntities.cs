using Duet.Shared.Contracts;

namespace Duet.Server.Data.Entities;

/// <summary>Сообщение чата. delete-for-both — soft-delete с хард-удалением через 30 дней.</summary>
public sealed class Message
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid SenderId { get; set; }
    public Guid ClientGuid { get; set; }
    public MessageKind Kind { get; set; }
    public string? Body { get; set; }
    public Guid? AttachmentId { get; set; }
    public Guid? ReplyToId { get; set; }
    public DateTimeOffset? EditedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Последнее прочитанное сообщение для каждого из двух участников.</summary>
public sealed class ChatRead
{
    public Guid CoupleId { get; set; }
    public Guid UserId { get; set; }
    public Guid? LastReadMessageId { get; set; }
    public DateTimeOffset LastReadAt { get; set; }
}

/// <summary>Реакция участника на сообщение.</summary>
public sealed class Reaction
{
    public Guid Id { get; set; }
    public Guid MessageId { get; set; }
    public Guid UserId { get; set; }
    public string Emoji { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Персональное закрепление сообщения; у каждого партнёра свой список.</summary>
public sealed class PinnedMessage
{
    public Guid MessageId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Метаданные медиафайла; само содержимое хранится на диске.</summary>
public sealed class Attachment
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid UploaderId { get; set; }
    public AttachmentKind Kind { get; set; }
    public string Path { get; set; } = string.Empty;
    public string? ThumbPath { get; set; }
    public string Mime { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public byte[] Sha256 { get; set; } = [];
    public int? DurationMs { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public string Status { get; set; } = "ready";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>Сессия чанковой resumable-загрузки; temp-файл на том же томе, что originals.</summary>
public sealed class UploadSession
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid UploaderId { get; set; }
    public AttachmentKind Kind { get; set; }
    public string DeclaredMime { get; set; } = string.Empty;
    public long DeclaredSizeBytes { get; set; }
    public byte[]? ExpectedSha256 { get; set; }
    public int ChunkSize { get; set; }
    public int TotalParts { get; set; }
    public int[] ReceivedParts { get; set; } = [];
    public string TempPath { get; set; } = string.Empty;
    public string Status { get; set; } = "init";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

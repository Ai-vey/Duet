namespace Duet.Server.Data.Entities;

/// <summary>Общий список пары (покупки / вишлист).</summary>
public sealed class SharedList
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid CreatedBy { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Emoji { get; set; } = "🛒";
    public string Color { get; set; } = "#A5B4FC";
    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>Пункт общего списка; client_guid уникален в пределах списка.</summary>
public sealed class SharedListItem
{
    public Guid Id { get; set; }
    public Guid ListId { get; set; }
    public string Text { get; set; } = string.Empty;
    public bool Checked { get; set; }
    public Guid? CheckedBy { get; set; }
    public int Position { get; set; }
    public Guid ClientGuid { get; set; }
    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>Отправленное объятие; ipsum-контент отсутствует, только короткая подпись.</summary>
public sealed class Hug
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid SenderId { get; set; }
    public string? Note { get; set; }
    public Guid ClientGuid { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Недельный дайджест: только счётчики и короткая подпись, без текста сообщений.</summary>
public sealed class WeeklyDigest
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public DateTimeOffset WeekStart { get; set; }
    public int MessageCount { get; set; }
    public int TaskCompletedCount { get; set; }
    public int HugCount { get; set; }
    public int ActiveDays { get; set; }
    public string? Highlight { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>«Капсула года»: сервер хранит только зашифрованный на клиенте архив.</summary>
public sealed class YearCapsule
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public int Year { get; set; }
    public byte[] EncryptedArchive { get; set; } = [];
    public string Sha256 { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? HotPurgedAt { get; set; }
}

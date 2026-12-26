using Duet.Shared.Contracts;

namespace Duet.Server.Data.Entities;

/// <summary>Пользователь пары. Пароль хранится только как Argon2id PHC-строка.</summary>
public sealed class User
{
    public Guid Id { get; set; }
    public string Login { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public DateTimeOffset PasswordChangedAt { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
    /// <summary>Публичный ключ X25519 для ECDH-шаринга цикла с партнёром.</summary>
    public byte[]? CyclePublicKey { get; set; }
    public int CycleKeyVersion { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Пара ровно из двух участников (в процессе приглашения — один).</summary>
public sealed class Couple
{
    public Guid Id { get; set; }
    public CoupleStatus Status { get; set; }
    public long MediaQuotaBytes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Участие пользователя в паре; максимум 2 записи на пару enforcing-триггером в БД.</summary>
public sealed class CoupleMember
{
    public Guid CoupleId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
}

/// <summary>Одноразовый инвайт-код: хранится только SHA-256 хэш, TTL 24 часа.</summary>
public sealed class Invite
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid CreatedBy { get; set; }
    public byte[] CodeHash { get; set; } = [];
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Устройство Android с привязкой FCM-токена.</summary>
public sealed class Device
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid DeviceId { get; set; }
    public string Platform { get; set; } = "android";
    public string? FcmToken { get; set; }
    public string? AppVersion { get; set; }
    public bool PushEnabled { get; set; } = true;
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Refresh-токен: хэш в БД, привязка к устройству и семейство для детекции повторного использования.</summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid DeviceRefId { get; set; }
    public byte[] TokenHash { get; set; } = [];
    public Guid FamilyId { get; set; }
    public Guid? ReplacedById { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

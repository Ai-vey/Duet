using Duet.Shared.Contracts;

namespace Duet.Server.Data.Entities;

/// <summary>
/// Зашифрованный профиль и настройки цикла одной владелицы.
/// Сервер не имеет ни ключа, ни plaintext-данных цикла.
/// </summary>
public sealed class CycleProfile
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public byte[] EncPayload { get; set; } = [];
    public byte[] Salt { get; set; } = [];
    public byte[] WrappedDek { get; set; } = [];
    public byte[]? RecoverySalt { get; set; }
    public byte[]? RecoveryWrappedDek { get; set; }
    public int KeyVersion { get; set; }
    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Зашифрованная запись цикла: период start/end, обильность, симптомы, настроение, заметки
/// находятся внутри enc_payload; в таблице нет ни одной plaintext-колонки с датами цикла.
/// </summary>
public sealed class CycleEntry
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public byte[] EncPayload { get; set; } = [];
    public Guid? ClientGuid { get; set; }
    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>
/// Явный opt-in шаринг цикла с партнёром; дефолт None, управление только у владелицы.
/// enc_payload зашифрован ECDH-ключом пары, сервер видит только уровень.
/// </summary>
public sealed class CycleShare
{
    public Guid Id { get; set; }
    public Guid CoupleId { get; set; }
    public Guid OwnerUserId { get; set; }
    public Guid PartnerUserId { get; set; }
    public CycleShareLevel Level { get; set; }
    public byte[]? EncPayload { get; set; }
    public long Version { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

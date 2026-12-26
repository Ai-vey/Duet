namespace Duet.Shared.Contracts;

/// <summary>
/// Профиль и настройки цикла: на сервере хранятся только зашифрованные блобы.
/// KEK = Argon2id(password, salt), DEK оборачивается KEK; recovery-код оборачивает тот же DEK.
/// </summary>
public sealed record CycleProfileDto(
    byte[] EncPayload,
    byte[] Salt,
    byte[] WrappedDek,
    byte[]? RecoverySalt,
    byte[]? RecoveryWrappedDek,
    int KeyVersion,
    long Version,
    DateTimeOffset UpdatedAt);

/// <summary>Обновление профиля цикла или атомарный rewrap при смене пароля.</summary>
public sealed record CycleProfileUpsertDto(
    byte[] EncPayload,
    byte[] Salt,
    byte[] WrappedDek,
    byte[]? RecoverySalt,
    byte[]? RecoveryWrappedDek,
    int KeyVersion,
    long BaseVersion);

/// <summary>Запись цикла: период, обильность, симптомы, настроение и заметки внутри enc_payload.</summary>
public sealed record CycleEntryDto(
    Guid Id,
    byte[] EncPayload,
    long Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt = null);

/// <summary>Создание или обновление зашифрованной записи цикла.</summary>
public sealed record CycleEntryUpsertDto(
    Guid ClientGuid,
    byte[] EncPayload,
    long? BaseVersion = null);

/// <summary>
/// Явный opt-in шаринг с партнёром. Управляет только владелица; payload шифруется
/// ECDH-ключом пары, сервер видит только уровень.
/// </summary>
public sealed record CycleShareDto(
    CycleShareLevel Level,
    byte[]? EncPayload,
    long Version,
    DateTimeOffset UpdatedAt);

/// <summary>Изменение уровня шаринга цикла (дефолт None).</summary>
public sealed record CycleShareUpsertDto(CycleShareLevel Level, byte[]? EncPayload, long BaseVersion);

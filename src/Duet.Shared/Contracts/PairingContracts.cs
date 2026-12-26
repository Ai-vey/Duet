namespace Duet.Shared.Contracts;

/// <summary>Метаданные одноразового инвайт-кода. Сам код никогда не возвращается после создания.</summary>
public sealed record InviteDto(
    Guid Id,
    Guid CreatedBy,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? UsedAt,
    DateTimeOffset? RevokedAt,
    DateTimeOffset CreatedAt);

/// <summary>Ответ создания инвайта: код и QR показываются владельцу один раз.</summary>
public sealed record InviteCreatedDto(
    InviteDto Invite,
    string Code,
    string QrUrl);

/// <summary>Проверка кода до регистрации второго пользователя (без раскрытия данных пары).</summary>
public sealed record PairPreviewDto(bool IsValid, DateTimeOffset? ExpiresAt);

/// <summary>Присоединение второго пользователя по одноразовому коду.</summary>
public sealed record PairAcceptRequest(
    string Code,
    string Login,
    string DisplayName,
    string Password,
    Guid DeviceId,
    string? FcmToken = null);

/// <summary>Ответ успешного пейринга: токены нового участника и идентификатор пары.</summary>
public sealed record PairAcceptResult(TokenPair Tokens, Guid CoupleId);

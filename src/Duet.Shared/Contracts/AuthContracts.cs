namespace Duet.Shared.Contracts;

/// <summary>Создание единственного owner-аккаунта при первом запуске сервера.</summary>
public sealed record SetupRequest(
    string Login,
    string DisplayName,
    string Password,
    Guid DeviceId,
    string? FcmToken = null);

/// <summary>Вход по логину и паролю с привязкой к устройству.</summary>
public sealed record LoginRequest(
    string Login,
    string Password,
    Guid DeviceId,
    string? FcmToken = null);

/// <summary>Обновление access-токена; refresh ротируется, хэш и привязка к устройству проверяются.</summary>
public sealed record RefreshRequest(string RefreshToken, Guid DeviceId);

/// <summary>Отзыв refresh-токена при выходе.</summary>
public sealed record LogoutRequest(string RefreshToken);

/// <summary>Пара токенов: access на 15 минут, refresh на 30 дней.</summary>
public sealed record TokenPair(
    string AccessToken,
    DateTimeOffset AccessExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshExpiresAt);

/// <summary>Атомарная смена пароля вместе с повторной обёрткой DEK цикла на клиенте.</summary>
public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword,
    CycleRewrapDto CycleRewrap);

/// <summary>Новые wrap-параметры цикла, вычисленные на клиенте после смены пароля.</summary>
public sealed record CycleRewrapDto(
    byte[] Salt,
    byte[] WrappedDek,
    byte[] RecoverySalt,
    byte[] RecoveryWrappedDek,
    int KeyVersion);

/// <summary>Обновление FCM-токена текущего устройства.</summary>
public sealed record FcmTokenRequest(string FcmToken);

/// <summary>Краткие данные текущего пользователя.</summary>
public sealed record MeDto(
    Guid Id,
    string Login,
    string DisplayName,
    UserRole Role,
    Guid CoupleId,
    CoupleStatus CoupleStatus,
    DateTimeOffset CreatedAt);

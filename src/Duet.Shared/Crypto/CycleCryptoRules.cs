using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace Duet.Shared.Crypto;

/// <summary>Параметры Argon2id; по умолчанию 64 МиБ / 3 итерации / 1 поток.</summary>
public sealed record Argon2Parameters(int MemoryKiB = 65536, int Iterations = 3, int Parallelism = 1);

/// <summary>
/// Материал ключа цикла. На сервер сохраняются только Salt, WrappedDek,
/// RecoverySalt и RecoveryWrappedDek; Dek и пароль никогда не сохраняются.
/// </summary>
public sealed record CycleKeyMaterial(
    byte[] Salt,
    byte[] WrappedDek,
    byte[] RecoverySalt,
    byte[] RecoveryWrappedDek,
    int KeyVersion,
    byte[] Dek);

/// <summary>
/// Формат E2E-шифрования цикла (одинаковый для клиента и тестов сервера):
/// KEK = Argon2id(пароль или recovery-код, salt), DEK — случайные 32 байта,
/// AES-256-GCM с префиксом [version:1][nonce:12][ciphertext][tag:16].
/// </summary>
public static class CycleCryptoRules
{
    public const byte FormatVersion = 1;
    public const int KeyBytes = 32;
    public const int NonceBytes = 12;
    public const int TagBytes = 16;
    public const int SaltBytes = 32;
    public const int WrappedDekBytes = 1 + NonceBytes + KeyBytes + TagBytes;

    /// <summary>Создаёт DEK и две независимые обёртки: на пароль и на recovery-код.</summary>
    public static CycleKeyMaterial Create(string password, string recoveryCode, Argon2Parameters? parameters = null, int keyVersion = 1)
    {
        var dek = RandomNumberGenerator.GetBytes(KeyBytes);
        return Wrap(dek, password, recoveryCode, parameters, keyVersion);
    }

    /// <summary>Оборачивает существующий DEK (rewrap при смене пароля или recovery-кода).</summary>
    public static CycleKeyMaterial Wrap(byte[] dek, string password, string recoveryCode, Argon2Parameters? parameters = null, int keyVersion = 1)
    {
        if (dek.Length != KeyBytes)
            throw new ArgumentException($"DEK должен быть {KeyBytes} байт.", nameof(dek));

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var recoverySalt = RandomNumberGenerator.GetBytes(SaltBytes);
        var kek = DeriveKek(password, salt, parameters);
        var recoveryKek = DeriveKek(recoveryCode, recoverySalt, parameters);

        return new CycleKeyMaterial(
            salt,
            AesGcmEncrypt(kek, dek),
            recoverySalt,
            AesGcmEncrypt(recoveryKek, dek),
            keyVersion,
            dek);
    }

    /// <summary>Извлекает DEK с помощью пароля владелицы.</summary>
    public static byte[] UnwrapWithPassword(byte[] wrappedDek, byte[] salt, string password, Argon2Parameters? parameters = null)
    {
        var kek = DeriveKek(password, salt, parameters);
        return AesGcmDecrypt(kek, wrappedDek);
    }

    /// <summary>Извлекает DEK с помощью recovery-кода, заданного при настройке цикла.</summary>
    public static byte[] UnwrapWithRecoveryCode(byte[] recoveryWrappedDek, byte[] recoverySalt, string recoveryCode, Argon2Parameters? parameters = null)
    {
        var recoveryKek = DeriveKek(recoveryCode, recoverySalt, parameters);
        return AesGcmDecrypt(recoveryKek, recoveryWrappedDek);
    }

    /// <summary>Шифрует JSON-полезную нагрузку цикла на клиенте.</summary>
    public static byte[] EncryptPayload(byte[] dek, byte[] plaintext)
    {
        if (dek.Length != KeyBytes)
            throw new ArgumentException($"DEK должен быть {KeyBytes} байт.", nameof(dek));
        return AesGcmEncrypt(dek, plaintext);
    }

    /// <summary>Расшифровывает полезную нагрузку цикла на клиенте.</summary>
    public static byte[] DecryptPayload(byte[] dek, byte[] encPayload)
    {
        if (dek.Length != KeyBytes)
            throw new ArgumentException($"DEK должен быть {KeyBytes} байт.", nameof(dek));
        return AesGcmDecrypt(dek, encPayload);
    }

    /// <summary>Выводит KEK через Argon2id из пароля и соли.</summary>
    public static byte[] DeriveKek(string secret, byte[] salt, Argon2Parameters? parameters = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        if (salt.Length != SaltBytes)
            throw new ArgumentException($"Соль должна быть {SaltBytes} байт.", nameof(salt));

        var p = parameters ?? new Argon2Parameters();
        var argon2 = new Argon2id(Encoding.UTF8.GetBytes(secret))
        {
            Salt = salt,
            DegreeOfParallelism = p.Parallelism,
            MemorySize = p.MemoryKiB,
            Iterations = p.Iterations
        };
        return argon2.GetBytes(KeyBytes);
    }

    private static byte[] AesGcmEncrypt(byte[] key, byte[] plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var result = new byte[1 + NonceBytes + plaintext.Length + TagBytes];
        result[0] = FormatVersion;
        nonce.CopyTo(result, 1);

        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(nonce, plaintext, result.AsSpan(1 + NonceBytes, plaintext.Length), result.AsSpan(1 + NonceBytes + plaintext.Length, TagBytes));

        return result;
    }

    private static byte[] AesGcmDecrypt(byte[] key, byte[] blob)
    {
        var minLength = 1 + NonceBytes + TagBytes;
        if (blob.Length < minLength)
            throw new CryptographicException("Зашифрованный блок повреждён: недостаточная длина.");
        if (blob[0] != FormatVersion)
            throw new CryptographicException("Неподдерживаемая версия формата шифрования.");

        var nonce = blob.AsSpan(1, NonceBytes);
        var ciphertextLength = blob.Length - minLength;
        var plaintext = new byte[ciphertextLength];

        using var aes = new AesGcm(key, TagBytes);
        aes.Decrypt(nonce,
            blob.AsSpan(1 + NonceBytes, ciphertextLength),
            blob.AsSpan(1 + NonceBytes + ciphertextLength, TagBytes),
            plaintext);

        return plaintext;
    }
}


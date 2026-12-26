using System.Security.Cryptography;
using System.Text;

namespace Duet.Shared.Crypto;

/// <summary>
/// E2E-шифрование «капсулы года» на клиенте: AES-256-GCM, KEK = Argon2id(пароль, соль).
/// Формат: [version:1][salt:16][nonce:12][ciphertext][tag:16]. Пароль на сервер не отправляется.
/// </summary>
public static class CapsuleCrypto
{
    private const byte Version = 1;
    private const int SaltBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private static readonly Argon2Parameters Params = new(MemoryKiB: 32768, Iterations: 2, Parallelism: 1);

    public static byte[] Seal(byte[] plaintext, string password)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("Пароль капсулы обязателен.", nameof(password));

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var kek = CycleCryptoRules.DeriveKek(password, salt, Params);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagBytes];
        using (var aes = new AesGcm(kek, TagBytes))
            aes.Encrypt(nonce, plaintext, ciphertext, tag);

        var result = new byte[1 + SaltBytes + NonceBytes + ciphertext.Length + TagBytes];
        result[0] = Version;
        salt.CopyTo(result, 1);
        nonce.CopyTo(result, 1 + SaltBytes);
        ciphertext.CopyTo(result, 1 + SaltBytes + NonceBytes);
        tag.CopyTo(result, 1 + SaltBytes + NonceBytes + ciphertext.Length);
        CryptographicOperations.ZeroMemory(kek);
        return result;
    }

    public static byte[] Open(byte[] blob, string password)
    {
        if (blob is null || blob.Length < 1 + SaltBytes + NonceBytes + TagBytes || blob[0] != Version)
            throw new CryptographicException("Неизвестный формат капсулы.");
        var salt = blob.AsSpan(1, SaltBytes).ToArray();
        var nonce = blob.AsSpan(1 + SaltBytes, NonceBytes);
        var tag = blob.AsSpan(blob.Length - TagBytes, TagBytes);
        var ciphertext = blob.AsSpan(1 + SaltBytes + NonceBytes, blob.Length - 1 - SaltBytes - NonceBytes - TagBytes);
        var kek = CycleCryptoRules.DeriveKek(password, salt, Params);
        var plaintext = new byte[ciphertext.Length];
        try
        {
            using var aes = new AesGcm(kek, TagBytes);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
            return plaintext;
        }
        finally { CryptographicOperations.ZeroMemory(kek); }
    }

    public static byte[] SealText(string text, string password) =>
        Seal(Encoding.UTF8.GetBytes(text), password);
}

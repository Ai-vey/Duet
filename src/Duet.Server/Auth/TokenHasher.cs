using System.Security.Cryptography;
using System.Text;

namespace Duet.Server.Auth;

/// <summary>SHA-256 хэши одноразовых кодов и refresh-токенов; в БД хранится только хэш.</summary>
public static class TokenHasher
{
    public static byte[] Sha256(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    public static string NewOpaqueToken(int bytes = 48) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    /// <summary>Код из 12 символов без легко путаемых 0/O/1/I/L.</summary>
    public static string NewInviteCode()
    {
        const string alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
        var bytes = RandomNumberGenerator.GetBytes(12);
        var chars = new char[12];
        for (var i = 0; i < bytes.Length; i++)
            chars[i] = alphabet[bytes[i] % alphabet.Length];
        return new string(chars);
    }
}

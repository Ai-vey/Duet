using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace Duet.Server.Auth;

/// <summary>Argon2id в PHC-формате: $argon2id$v=19$m=65536,t=3,p=1$&lt;salt&gt;$&lt;hash&gt;.</summary>
public static class Argon2PasswordHasher
{
    public const int SaltBytes = 16;
    public const int HashBytes = 32;
    public const int MemoryKiB = 65536;
    public const int Iterations = 3;
    public const int Parallelism = 1;

    public static string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Derive(password, salt, MemoryKiB, Iterations, Parallelism);
        return $"$argon2id$v=19$m={MemoryKiB},t={Iterations},p={Parallelism}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string storedHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(storedHash))
            return false;

        var parts = storedHash.Split('$');
        if (parts.Length != 6 || parts[1] != "argon2id" || parts[2] != "v=19")
            return false;

        var paramsPart = parts[3];
        var paramMap = paramsPart.Split(',')
            .Select(p => p.Split('='))
            .Where(kv => kv.Length == 2)
            .ToDictionary(kv => kv[0], kv => kv[1]);

        if (!paramMap.TryGetValue("m", out var mText) ||
            !paramMap.TryGetValue("t", out var tText) ||
            !paramMap.TryGetValue("p", out var pText) ||
            !int.TryParse(mText, out var memoryKiB) ||
            !int.TryParse(tText, out var iterations) ||
            !int.TryParse(pText, out var parallelism))
            return false;

        try
        {
            var salt = Convert.FromBase64String(parts[4]);
            var expected = Convert.FromBase64String(parts[5]);
            if (expected.Length != HashBytes)
                return false;

            var actual = Derive(password, salt, memoryKiB, iterations, parallelism);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] Derive(string password, byte[] salt, int memoryKiB, int iterations, int parallelism)
    {
        var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memoryKiB,
            Iterations = iterations,
            DegreeOfParallelism = parallelism
        };
        return argon2.GetBytes(HashBytes);
    }
}

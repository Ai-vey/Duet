using System.Text;

namespace Duet.Server.Common;

/// <summary>Непрозрачный keyset-курсор для cursor-based пагинации.</summary>
public static class CursorCodec
{
    public static string Encode(DateTimeOffset createdAt, Guid id)
    {
        var raw = $"{createdAt.UtcDateTime:O}|{id:N}";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static bool TryDecode(string? cursor, out DateTimeOffset createdAt, out Guid id)
    {
        createdAt = default;
        id = default;
        if (string.IsNullOrWhiteSpace(cursor))
            return false;

        try
        {
            var padded = cursor.Replace('-', '+').Replace('_', '/');
            padded += new string('=', (4 - padded.Length % 4) % 4);
            var raw = Encoding.UTF8.GetString(Convert.FromBase64String(padded));
            var parts = raw.Split('|');
            if (parts.Length != 2) return false;
            createdAt = DateTimeOffset.Parse(parts[0]).ToUniversalTime();
            id = Guid.Parse(parts[1]);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

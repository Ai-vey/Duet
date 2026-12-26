namespace Duet.Shared;

/// <summary>Проверка базового адреса сервера перед сохранением и использованием в HTTP-запросах.</summary>
public static class ServerUrlRules
{
    public const string Default = "https://10.0.2.2:7266";

    public static string Normalize(string? value) => value?.Trim().TrimEnd('/') ?? "";

    public static bool IsValid(string? value)
    {
        var url = Normalize(value);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme is not ("https" or "http")) return false;
        if (uri.Port is < 1 or > 65535) return false;
        if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return false;
        return uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 or UriHostNameType.Dns;
    }
}

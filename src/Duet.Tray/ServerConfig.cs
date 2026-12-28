using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text.Json;

namespace Duet.Tray;

internal static class ServerConfig
{
    public static Uri ResolveHealthUri(string[] args)
    {
        var argUrl = args.FirstOrDefault(a => a.StartsWith("--url=", StringComparison.OrdinalIgnoreCase))
            ?.Substring("--url=".Length);
        var envUrl = Environment.GetEnvironmentVariable("DUET_SERVER_URL");
        var configured = !string.IsNullOrWhiteSpace(argUrl) ? argUrl
            : !string.IsNullOrWhiteSpace(envUrl) ? envUrl
            : ReadPublishedKestrelUrl();

        if (string.IsNullOrWhiteSpace(configured))
            configured = "https://127.0.0.1:7266";

        if (!configured.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !configured.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            configured = "https://" + configured;

        var baseUri = new Uri(configured.TrimEnd('/'));
        return new Uri(baseUri, "/health");
    }

    private static string? ReadPublishedKestrelUrl()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Duet", "Server", "appsettings.Local.json");
        if (!File.Exists(path)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.TryGetProperty("Kestrel", out var kestrel) &&
                kestrel.TryGetProperty("Endpoints", out var endpoints) &&
                endpoints.TryGetProperty("Https", out var https) &&
                https.TryGetProperty("Url", out var url))
            {
                var raw = url.GetString();
                if (!string.IsNullOrWhiteSpace(raw))
                    return raw.Replace("0.0.0.0", "127.0.0.1", StringComparison.Ordinal)
                              .Replace("+", "127.0.0.1", StringComparison.Ordinal);
            }
        }
        catch (JsonException) { }
        return null;
    }

    public static bool IsLoopback(Uri uri) =>
        uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        IPAddress.TryParse(uri.Host, out var ip) && IPAddress.IsLoopback(ip);

    public static string? FindAdminExe()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Duet.Admin", "bin", "Release", "net10.0-windows", "Duet.Admin.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Duet", "Admin", "Duet.Admin.exe"),
        };
        return candidates.Select(Path.GetFullPath).FirstOrDefault(File.Exists);
    }

    public static (double CpuPercent, long MemoryMb, TimeSpan Uptime) ReadProcessMetrics(
        long previousCpuTicks, DateTime previousSample)
    {
        using var process = Process.GetProcessesByName("Duet.Server").FirstOrDefault();
        if (process is null) return (0, 0, TimeSpan.Zero);

        var now = DateTime.UtcNow;
        var ticks = process.TotalProcessorTime.Ticks;
        var elapsed = (now - previousSample).TotalSeconds;
        var cpu = previousCpuTicks > 0 && elapsed > 0
            ? Math.Max(0, (ticks - previousCpuTicks) / (double)TimeSpan.TicksPerSecond / elapsed /
                       Math.Max(1, Environment.ProcessorCount) * 100)
            : 0;
        var memoryMb = process.WorkingSet64 / (1024 * 1024);
        TimeSpan uptime = TimeSpan.Zero;
        try { uptime = now - process.StartTime.ToUniversalTime(); }
        catch (InvalidOperationException) { }
        return (Math.Min(100, cpu), memoryMb, uptime);
    }
}

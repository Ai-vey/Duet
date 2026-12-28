namespace Duet.Tray;

public enum ServerState { Healthy, Degraded, Offline }

public sealed record ServerStatus(
    ServerState State,
    long LatencyMs,
    double CpuPercent,
    long MemoryMb,
    TimeSpan Uptime,
    DateTimeOffset CheckedAt,
    string? Error = null)
{
    public string StateText => State switch
    {
        ServerState.Healthy => "Работает",
        ServerState.Degraded => "Медленный ответ",
        _ => "Недоступен"
    };
}

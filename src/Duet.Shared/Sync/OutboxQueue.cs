using System.Text.Json;

namespace Duet.Shared.Sync;

/// <summary>Одна отложенная запись исходящего изменения (оффлайн-outbox).</summary>
public sealed record OutboxEnvelope(
    Guid Id,
    string Method,
    string Route,
    string? BodyJson,
    string? IdempotencyKey,
    int Attempts,
    DateTimeOffset CreatedAt,
    string? LastError,
    string? ServerUrl = null);

/// <summary>Политика повторов outbox: идемпотентность по client_guid и разграничение постоянных/временных ошибок.</summary>
public static class OutboxQueue
{
    public const int MaxAttempts = 20;

    public static string? ExtractIdempotencyKey(string? bodyJson)
    {
        if (string.IsNullOrWhiteSpace(bodyJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(bodyJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (doc.RootElement.TryGetProperty("clientGuid", out var guid) && guid.TryGetGuid(out var g))
                return g.ToString();
            if (doc.RootElement.TryGetProperty("ClientGuid", out var guid2) && guid2.TryGetGuid(out var g2))
                return g2.ToString();
            return null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Повторная постановка той же операции с тем же client_guid заменяет исходную.</summary>
    public static IReadOnlyList<OutboxEnvelope> Dedupe(IEnumerable<OutboxEnvelope> operations, OutboxEnvelope incoming)
    {
        var list = operations.Where(x => x.Id != incoming.Id).ToList();
        if (incoming.IdempotencyKey is { } key)
            list.RemoveAll(x => x.IdempotencyKey == key && x.Route == incoming.Route);
        list.Add(incoming);
        return list.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).ToList();
    }

    /// <summary>HTTP 0 = сетевая ошибка; постоянные 4xx (кроме 408/429) не повторяются.</summary>
    public static bool ShouldRetry(int status, int attempts) =>
        attempts < MaxAttempts && (status == 0 || status == 408 || status == 429 || status >= 500);
}

using Duet.Shared.Sync;

namespace Duet.Domain.Tests;

/// <summary>Проверки оффлайн-outbox: идемпотентность, порядок и политика повторов.</summary>
public sealed class OutboxTests
{
    private static OutboxEnvelope Op(string key, DateTimeOffset at, Guid? id = null) => new(
        id ?? Guid.NewGuid(), "POST", "/api/v1/tasks",
        string.IsNullOrEmpty(key) ? null : $"{{\"clientGuid\":\"{key}\"}}",
        key, 0, at, null);

    [Fact]
    public void ExtractIdempotencyKey_ReadsClientGuid_CaseInsensitive()
    {
        Assert.Equal("11111111-1111-1111-1111-111111111111",
            OutboxQueue.ExtractIdempotencyKey("{\"clientGuid\":\"11111111-1111-1111-1111-111111111111\"}"));
        Assert.Equal("22222222-2222-2222-2222-222222222222",
            OutboxQueue.ExtractIdempotencyKey("{\"ClientGuid\":\"22222222-2222-2222-2222-222222222222\"}"));
        Assert.Null(OutboxQueue.ExtractIdempotencyKey("{\"title\":\"без guid\"}"));
        Assert.Null(OutboxQueue.ExtractIdempotencyKey(null));
    }

    [Fact]
    public void Dedupe_ReplacesSameOperationByClientGuid_AndKeepsOrder()
    {
        var t0 = DateTimeOffset.UtcNow;
        var a = Op("33333333-3333-3333-3333-333333333333", t0);
        var b = Op("44444444-4444-4444-4444-444444444444", t0.AddSeconds(1));
        var retry = a with { Id = Guid.NewGuid(), Attempts = 2 };

        var result = OutboxQueue.Dedupe([a, b], retry);

        Assert.Equal(2, result.Count);
        Assert.Equal(retry.Id, result[0].Id);
        Assert.Equal(b.Id, result[1].Id);
    }

    [Fact]
    public void ShouldRetry_TransientOnly_AndRespectsMaxAttempts()
    {
        foreach (var code in new[] { 0, 408, 429, 500, 503 })
            Assert.True(OutboxQueue.ShouldRetry(code, 1));
        foreach (var code in new[] { 400, 401, 403, 404, 409, 422 })
            Assert.False(OutboxQueue.ShouldRetry(code, 1));
        Assert.False(OutboxQueue.ShouldRetry(503, OutboxQueue.MaxAttempts));
    }
}

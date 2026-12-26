using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Duet.Shared.Sync;

namespace Duet.App.Services;

/// <summary>Очередь отложенных записей: отправляет при восстановлении связи, соблюдая порядок и идемпотентность.</summary>
public sealed class OutboxService(LocalCache cache, SessionStore session)
{
    private readonly SemaphoreSlim _flushLock = new(1, 1);

    public event Action? Changed;

    public Task<int> PendingCountAsync() => cache.OutboxCountAsync();

    public async Task EnqueueAsync(HttpMethod method, string route, object? body, CancellationToken ct = default)
    {
        var json = body is null ? null : JsonSerializer.Serialize(body, Json.Options);
        var op = new OutboxEnvelope(
            Guid.NewGuid(), method.Method, route, json,
            OutboxQueue.ExtractIdempotencyKey(json), 0, DateTimeOffset.UtcNow, null,
            session.ServerUrl);
        await cache.EnqueueOutboxAsync(op);
        Changed?.Invoke();
    }

    /// <summary>Возвращает число успешно отправленных операций; постоянные ошибки удаляются из очереди.</summary>
    public async Task<int> FlushAsync(ApiClient http, CancellationToken ct = default)
    {
        if (!await _flushLock.WaitAsync(0, ct)) return 0;
        try
        {
            var sent = 0;
            foreach (var original in await cache.GetOutboxAsync())
            {
                ct.ThrowIfCancellationRequested();
                var op = original;
                // Операции адресованы тому серверу, на котором созданы: не отправляем их на другой.
                if (op.ServerUrl is { } target && !string.Equals(target, session.ServerUrl, StringComparison.Ordinal))
                    continue;
                int status;
                string? error = null;
                try
                {
                    using var req = new HttpRequestMessage(new HttpMethod(op.Method), session.ServerUrl + op.Route);
                    if (op.BodyJson is not null)
                        req.Content = new StringContent(op.BodyJson, System.Text.Encoding.UTF8, "application/json");
                    using var resp = await http.SendOutboxAsync(req, ct);
                    status = (int)resp.StatusCode;
                    if (resp.IsSuccessStatusCode)
                    {
                        await cache.RemoveOutboxAsync(op.Id);
                        sent++;
                        continue;
                    }
                    // 401 при истёкшем access-токене не означает потерю операции.
                    if (status == 401) status = 408;
                }
                catch (ApiException ex) { status = ex.Status; error = ex.Message; }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or SocketException)
                {
                    status = ex is TaskCanceledException && !ct.IsCancellationRequested ? 408 : 0;
                    error = ex.Message;
                }
                catch (Exception ex)
                {
                    status = 0;
                    error = ex.Message;
                }

                var attempts = op.Attempts + 1;
                var lastError = error ?? $"HTTP {status}";
                if (OutboxQueue.ShouldRetry(status, attempts))
                    await cache.UpdateOutboxAsync(op with { Attempts = attempts, LastError = lastError });
                else
                    await cache.RemoveOutboxAsync(op.Id);
                Changed?.Invoke();
            }
            if (sent > 0) Changed?.Invoke();
            return sent;
        }
        finally { _flushLock.Release(); }
    }
}

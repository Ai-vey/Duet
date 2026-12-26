using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Duet.Shared;
using Duet.Shared.Contracts;

namespace Duet.App.Services;

/// <summary>Ошибка API с машиночитаемым кодом ProblemDetails.</summary>
public sealed class ApiException(int status, string code, string? detail) : Exception(detail ?? code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

/// <summary>Результат обновления токена: сетевой сбой не должен завершать сессию.</summary>
internal enum RefreshOutcome { Success, NetworkFailure, Rejected }

/// <summary>HTTP-клиент с JWT и однократным авто-refresh при 401.</summary>
public sealed class ApiClient(SessionStore session, OutboxService outbox)
{
    private readonly HttpClient _http = CreateHttp();
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private int _sessionExpired;

    /// <summary>Сессия безвозвратно истекла (refresh отклонён) — требуется повторный вход.</summary>
    public event Action? SessionExpired;

    /// <summary>Сбрасывает однократный флаг истечения после нового входа.</summary>
    public void ResetSessionExpired() => Interlocked.Exchange(ref _sessionExpired, 0);

    private static HttpClient CreateHttp()
    {
        var handler = new SocketsHttpHandler
        {
            // При переключении Wi-Fi / мобильной сети / VPN старые сокеты не должны зависать.
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = TimeSpan.FromSeconds(10)
        };
#if DEBUG
        // Dev-сертификат Kestrel не доверен физическому телефону — только в отладке.
        handler.SslOptions.RemoteCertificateValidationCallback =
            (_, _, _, _) => true;
#endif
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
    }

    public Task<T?> GetAsync<T>(string route, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Get, route, null, ct);

    public Task<T?> PostAsync<T>(string route, object? body, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Post, route, body, ct);

    public Task<T?> PatchAsync<T>(string route, object body, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Patch, route, body, ct);

    public Task PostAsync(string route, object? body, CancellationToken ct = default) =>
        SendAsync<object>(HttpMethod.Post, route, body, ct);

    public Task DeleteAsync(string route, CancellationToken ct = default) =>
        SendAsync<object>(HttpMethod.Delete, route, null, ct);

    public Task<T?> DeleteAsync<T>(string route, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Delete, route, null, ct);

    public Task<T?> PutAsync<T>(string route, object body, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Put, route, body, ct);

    public async Task<byte[]> GetBytesAsync(string route, CancellationToken ct = default)
    {
        using var resp = await SendCoreAsync(HttpMethod.Get, route, null, allowRefresh: true, ct);
        if (!resp.IsSuccessStatusCode)
            throw await ToApiExceptionAsync(resp, ct);
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<T?> SendBytesAsync<T>(HttpMethod method, string route, byte[] body,
        string contentType, CancellationToken ct = default)
    {
        using var resp = await SendBytesCoreAsync(method, route, body, contentType, allowRefresh: true, ct);
        if (resp.StatusCode == HttpStatusCode.NoContent) return default;
        if (!resp.IsSuccessStatusCode)
            throw await ToApiExceptionAsync(resp, ct);
        return await JsonSerializer.DeserializeAsync<T>(
            await resp.Content.ReadAsStreamAsync(ct), Json.Options, ct);
    }

    private static async Task<ApiException> ToApiExceptionAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        var problem = await ReadProblemAsync(resp, ct);
        return new ApiException((int)resp.StatusCode, problem?.Code ?? "http_error",
            problem?.Detail ?? resp.ReasonPhrase);
    }

    private static async Task<ApiProblem?> ReadProblemAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<ApiProblem>(
                await resp.Content.ReadAsStreamAsync(ct), Json.Options, ct);
        }
        catch (Exception ex) when (ex is JsonException or HttpRequestException or ObjectDisposedException)
        {
            return null;
        }
    }

    private string BuildUrl(string route)
    {
        var baseUrl = session.ServerUrl;
        if (!ServerUrlRules.IsValid(baseUrl))
            throw new ApiException(0, "invalid_server_url", "Некорректный адрес сервера — проверьте настройки.");
        return baseUrl + route;
    }

    private static ApiException NetworkError(Exception ex) =>
        new(0, "network_error", "Нет связи с сервером.");

    private async Task<HttpResponseMessage> SendBytesCoreAsync(
        HttpMethod method, string route, byte[] body, string contentType, bool allowRefresh, CancellationToken ct)
    {
        var tokens = await session.GetTokensAsync();
        using var req = new HttpRequestMessage(method, BuildUrl(route));
        if (tokens is not null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        req.Content = new ByteArrayContent(body);
        req.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        HttpResponseMessage resp;
        try { resp = await _http.SendAsync(req, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or SocketException)
        {
            throw NetworkError(ex);
        }
        if (resp.StatusCode == HttpStatusCode.Unauthorized)
        {
            var outcome = allowRefresh && tokens is not null
                ? await TryRefreshAsync(tokens, ct)
                : RefreshOutcome.Rejected;
            if (outcome == RefreshOutcome.Success)
            {
                resp.Dispose();
                return await SendBytesCoreAsync(method, route, body, contentType, false, ct);
            }
            if (outcome == RefreshOutcome.Rejected && tokens is not null) NotifySessionExpired(route);
        }
        return resp;
    }

    private async Task<T?> SendAsync<T>(HttpMethod method, string route, object? body, CancellationToken ct)
    {
        using var resp = await SendCoreAsync(method, route, body, allowRefresh: true, ct);
        if (resp.StatusCode == HttpStatusCode.NoContent) return default;
        if (!resp.IsSuccessStatusCode)
            throw await ToApiExceptionAsync(resp, ct);
        return await JsonSerializer.DeserializeAsync<T>(
            await resp.Content.ReadAsStreamAsync(ct), Json.Options, ct);
    }

    /// <summary>
    /// Отправка из outbox без повторной постановки в очередь; при 401 один раз обновляет токен,
    /// а при сетевом сбое refresh не сбрасывает сессию и не удаляет операцию.
    /// </summary>
    public async Task<HttpResponseMessage> SendOutboxAsync(HttpRequestMessage req, CancellationToken ct)
    {
        var tokens = await session.GetTokensAsync();
        if (tokens is not null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        HttpResponseMessage resp;
        try { resp = await _http.SendAsync(req, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or SocketException)
        {
            throw NetworkError(ex);
        }
        if (resp.StatusCode == HttpStatusCode.Unauthorized && tokens is not null)
        {
            var outcome = await TryRefreshAsync(tokens, ct);
            if (outcome == RefreshOutcome.Success)
            {
                resp.Dispose();
                using var retry = new HttpRequestMessage(req.Method, req.RequestUri);
                if (req.Content is not null)
                    retry.Content = new StringContent(await req.Content.ReadAsStringAsync(ct),
                        System.Text.Encoding.UTF8, req.Content.Headers.ContentType?.MediaType ?? "application/json");
                return await _http.SendAsync(retry, ct);
            }
            if (outcome == RefreshOutcome.Rejected)
                NotifySessionExpired(req.RequestUri?.AbsolutePath ?? "");
        }
        return resp;
    }

    private async Task<HttpResponseMessage> SendCoreAsync(
        HttpMethod method, string route, object? body, bool allowRefresh, CancellationToken ct)
    {
        var tokens = await session.GetTokensAsync();
        using var req = new HttpRequestMessage(method, BuildUrl(route));
        if (tokens is not null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        if (body is not null)
            req.Content = JsonContent.Create(body, options: Json.Options);

        HttpResponseMessage resp;
        try
        {
            resp = await _http.SendAsync(req, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or SocketException)
        {
            // Нет связи: сохраняем изменение, чтобы отправить при восстановлении.
            // Отменённая навигацией/выходом операция в очередь не попадает.
            if (allowRefresh && tokens is not null && IsWrite(method) && !ct.IsCancellationRequested
                && route != ApiRoutes.Auth.Logout)
                await outbox.EnqueueAsync(method, route, body, CancellationToken.None);
            throw NetworkError(ex);
        }
        if (resp.StatusCode == HttpStatusCode.Unauthorized)
        {
            var outcome = allowRefresh && tokens is not null
                ? await TryRefreshAsync(tokens, ct)
                : RefreshOutcome.Rejected;
            if (outcome == RefreshOutcome.Success)
            {
                resp.Dispose();
                return await SendCoreAsync(method, route, body, allowRefresh: false, ct);
            }
            if (outcome == RefreshOutcome.Rejected && tokens is not null) NotifySessionExpired(route);
        }
        return resp;
    }

    private void NotifySessionExpired(string route)
    {
        // Ошибки ввода на экране входа не должны сбрасывать сессию и менять корень.
        if (route.StartsWith($"{ApiRoutes.V1}/auth/", StringComparison.Ordinal)
            || route.StartsWith($"{ApiRoutes.V1}/pairing/", StringComparison.Ordinal)) return;
        if (Interlocked.Exchange(ref _sessionExpired, 1) == 0)
            MainThread.BeginInvokeOnMainThread(() => SessionExpired?.Invoke());
    }

    private static bool IsWrite(HttpMethod method) =>
        method == HttpMethod.Post || method == HttpMethod.Patch
        || method == HttpMethod.Put || method == HttpMethod.Delete;

    private async Task<RefreshOutcome> TryRefreshAsync(TokenPair stale, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return RefreshOutcome.NetworkFailure;
        await _refreshLock.WaitAsync(ct);
        try
        {
            // Параллельный запрос мог уже обновить токены.
            var current = await session.GetTokensAsync();
            if (current is not null && current.AccessToken != stale.AccessToken)
                return RefreshOutcome.Success;

            using var req = new HttpRequestMessage(HttpMethod.Post, BuildUrl(ApiRoutes.Auth.Refresh));
            req.Content = JsonContent.Create(new RefreshRequest(stale.RefreshToken, session.DeviceId), options: Json.Options);
            HttpResponseMessage resp;
            try { resp = await _http.SendAsync(req, ct); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or SocketException)
            {
                System.Diagnostics.Debug.WriteLine($"Сеть при обновлении токена: {ex.Message}");
                return RefreshOutcome.NetworkFailure;
            }
            using (resp)
            {
                if (!resp.IsSuccessStatusCode)
                    return (int)resp.StatusCode >= 500 || resp.StatusCode == HttpStatusCode.RequestTimeout
                        || resp.StatusCode == HttpStatusCode.TooManyRequests
                        ? RefreshOutcome.NetworkFailure : RefreshOutcome.Rejected;
                var fresh = await JsonSerializer.DeserializeAsync<TokenPair>(
                    await resp.Content.ReadAsStreamAsync(ct), Json.Options, ct);
                if (fresh is null) return RefreshOutcome.Rejected;
                await session.SetTokensAsync(fresh);
                return RefreshOutcome.Success;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or SocketException)
        {
            return RefreshOutcome.NetworkFailure;
        }
        finally { _refreshLock.Release(); }
    }
}

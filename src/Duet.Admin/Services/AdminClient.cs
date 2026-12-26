using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Duet.Shared.Contracts;

namespace Duet.Admin.Services;

/// <summary>Клиент админ API (только role=owner, только метаданные).</summary>
public sealed class AdminClient
{
    private readonly HttpClient _http;
    private string? _token;
    private string? _login;
    private string? _password;
    private readonly string _configDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Duet.Admin");

    public string ServerUrl { get; set; }
    public bool IsAuthenticated => _token is not null;

    public AdminClient()
    {
        Directory.CreateDirectory(_configDir);
        var file = Path.Combine(_configDir, "server.txt");
        ServerUrl = File.Exists(file) ? File.ReadAllText(file).Trim().TrimEnd('/') : "https://127.0.0.1:7266";

#if DEBUG
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
#else
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
#endif
    }

    public void SaveServerUrl(string url)
    {
        ServerUrl = url.Trim().TrimEnd('/');
        File.WriteAllText(Path.Combine(_configDir, "server.txt"), ServerUrl);
    }

    public async Task LoginAsync(string login, string password, CancellationToken ct = default)
    {
        _token = null;
        using var resp = await _http.PostAsJsonAsync($"{ServerUrl}{ApiRoutes.Auth.Login}",
            new LoginRequest(login, password, Guid.NewGuid()), ct);
        await EnsureSuccessAsync(resp, "Не удалось войти. Проверьте логин, пароль и адрес сервера.", ct);
        var tokens = await resp.Content.ReadFromJsonAsync<TokenPair>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Пустой ответ сервера при входе.");
        _token = tokens.AccessToken;
        try
        {
            var me = await GetRawAsync<MeDto>(ApiRoutes.Auth.Me, ct)
                ?? throw new InvalidOperationException("Не удалось проверить роль пользователя.");
            if (me.Role != UserRole.Owner)
                throw new UnauthorizedAccessException("Админка доступна только владельцу (role=owner).");
        }
        catch { _token = null; throw; }
        _login = login;
        _password = password;
    }

    public void Logout()
    {
        _token = null;
        _login = null;
        _password = null;
    }

    public Task<AdminDashboardDto> DashboardAsync(CancellationToken ct = default) =>
        GetAsync<AdminDashboardDto>(ApiRoutes.Admin.Dashboard, ct);

    public Task<IReadOnlyList<AdminUserDto>> UsersAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<AdminUserDto>>(ApiRoutes.Admin.Users, ct);

    public Task<IReadOnlyList<AdminSessionDto>> SessionsAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<AdminSessionDto>>(ApiRoutes.Admin.Sessions, ct);

    public Task<IReadOnlyList<AdminCoupleQuotaDto>> QuotasAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<AdminCoupleQuotaDto>>(ApiRoutes.Admin.Quotas, ct);

    public Task<IReadOnlyList<AdminStorageItemDto>> StorageAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<AdminStorageItemDto>>($"{ApiRoutes.Admin.Storage}?limit=100", ct);

    public Task<IReadOnlyList<AdminLogDto>> LogsAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<AdminLogDto>>($"{ApiRoutes.Admin.Logs}?limit=100", ct);

    public async Task<(bool Enabled, int HourUtc)> BackupScheduleAsync(CancellationToken ct = default)
    {
        var dto = await GetAsync<BackupScheduleDto>(ApiRoutes.Admin.BackupSchedule, ct);
        return (dto.Enabled, dto.HourUtc);
    }

    public async Task SetBackupScheduleAsync(bool enabled, int hourUtc, CancellationToken ct = default)
    {
        using var resp = await SendAsync(HttpMethod.Put, ApiRoutes.Admin.BackupSchedule,
            new AdminBackupScheduleDto(enabled, hourUtc), ct);
        await EnsureSuccessAsync(resp, "Не удалось сохранить расписание бэкапов.", ct);
    }

    public async Task<string> BackupNowAsync(CancellationToken ct = default)
    {
        using var resp = await SendAsync(HttpMethod.Post, ApiRoutes.Admin.BackupNow, null, ct);
        await EnsureSuccessAsync(resp, "Не удалось создать бэкап.", ct);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("file").GetString() ?? "";
    }

    public async Task BroadcastPushAsync(string reason, CancellationToken ct = default)
    {
        using var resp = await SendAsync(HttpMethod.Post, ApiRoutes.Admin.BroadcastPush,
            new AdminBroadcastPushRequest(reason), ct);
        await EnsureSuccessAsync(resp, "Не удалось отправить tickle.", ct);
    }

    public async Task RevokeSessionAsync(Guid id, CancellationToken ct = default)
    {
        using var resp = await SendAsync(HttpMethod.Delete, $"{ApiRoutes.Admin.Sessions}/{id}", null, ct);
        await EnsureSuccessAsync(resp, "Не удалось отозвать сессию.", ct);
    }

    public async Task SetQuotaAsync(Guid coupleId, long bytes, CancellationToken ct = default)
    {
        using var resp = await SendAsync(HttpMethod.Put, $"{ApiRoutes.Admin.Quotas}/{coupleId}",
            new AdminQuotaUpdateDto(bytes), ct);
        await EnsureSuccessAsync(resp, "Не удалось изменить квоту.", ct);
    }

    public async Task<AdminResetPasswordResult> ResetPasswordAsync(Guid userId, CancellationToken ct = default)
    {
        using var resp = await SendAsync(HttpMethod.Post, $"{ApiRoutes.Admin.Users}/{userId}/reset-password", null, ct);
        await EnsureSuccessAsync(resp, "Не удалось сбросить пароль.", ct);
        return await resp.Content.ReadFromJsonAsync<AdminResetPasswordResult>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Пустой ответ сервера.");
    }

    private sealed record BackupScheduleDto(bool Enabled, int HourUtc);

    private async Task<T> GetAsync<T>(string path, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var result = await GetRawAsync<T>(path, ct);
            if (result is not null) return result;
            if (_login is not null && _password is not null)
            {
                try { await LoginAsync(_login, _password, ct); continue; }
                catch { throw new UnauthorizedAccessException("Сессия истекла, повторите вход."); }
            }
            throw new UnauthorizedAccessException("Требуется вход.");
        }
        throw new UnauthorizedAccessException("Требуется повторный вход.");
    }

    private async Task<T?> GetRawAsync<T>(string path, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{ServerUrl}{path}");
        if (_token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var resp = await _http.SendAsync(req, ct);
        if (resp.StatusCode == HttpStatusCode.Unauthorized) return default;
        await EnsureSuccessAsync(resp, "Ошибка запроса к серверу.", ct);
        return await resp.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(method, $"{ServerUrl}{path}");
        if (_token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (body is not null) req.Content = JsonContent.Create(body);
        return await _http.SendAsync(req, ct);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage resp, string fallback, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode) return;
        string detail = fallback;
        try
        {
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String)
                detail = d.GetString() ?? detail;
        }
        catch (JsonException) { }
        throw new HttpRequestException($"{detail} (HTTP {(int)resp.StatusCode})");
    }
}

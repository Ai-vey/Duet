using System.Text.Json;
using Duet.Shared;
using Microsoft.Maui.Storage;
using Duet.Shared.Contracts;

namespace Duet.App.Services;

/// <summary>Сессия: токены в SecureStorage, настройки и курсор синхронизации в Preferences.</summary>
public sealed class SessionStore
{
    private const string KeyTokens = "duet.tokens";
    private const string KeyMe = "duet.me";
    private const string KeyServer = "duet.server";
    private const string KeyDevice = "duet.device";
    private const string KeyCursor = "duet.sync.cursor";
    private const string KeyTheme = "duet.theme";

    /// <summary>Адрес сервера; при повреждённом значении в настройках возвращается безопасный дефолт.</summary>
    public string ServerUrl
    {
        get
        {
            var stored = ServerUrlRules.Normalize(Preferences.Get(KeyServer, ""));
            return ServerUrlRules.IsValid(stored) ? stored : ServerUrlRules.Default;
        }
        set => Preferences.Set(KeyServer, ServerUrlRules.Normalize(value));
    }

    public Guid DeviceId
    {
        get
        {
            if (Guid.TryParse(Preferences.Get(KeyDevice, ""), out var id)) return id;
            id = Guid.NewGuid();
            Preferences.Set(KeyDevice, id.ToString());
            return id;
        }
    }

    /// <summary>system | light | dark.</summary>
    public string Theme
    {
        get => Preferences.Get(KeyTheme, "system");
        set => Preferences.Set(KeyTheme, value);
    }

    public string? SyncCursor
    {
        get => Preferences.Get(KeyCursor, (string?)null);
        set => Preferences.Set(KeyCursor, value);
    }

    public MeDto? Me
    {
        get
        {
            try
            {
                return Preferences.Get(KeyMe, "") is { Length: > 0 } json
                    ? JsonSerializer.Deserialize<MeDto>(json, Json.Options) : null;
            }
            catch (JsonException) { return null; }
        }
        set => Preferences.Set(KeyMe, value is null ? "" : JsonSerializer.Serialize(value, Json.Options));
    }

    public async Task<TokenPair?> GetTokensAsync()
    {
        try
        {
            return await SecureStorage.GetAsync(KeyTokens) is { Length: > 0 } json
                ? JsonSerializer.Deserialize<TokenPair>(json, Json.Options) : null;
        }
        catch (Exception ex)
        {
            // Android Keystore мог сбросить ключи при восстановлении/обновлении — считаем сессию отсутствующей.
            System.Diagnostics.Debug.WriteLine($"Токены недоступны: {ex.Message}");
            try { SecureStorage.Remove(KeyTokens); } catch { /* best effort */ }
            return null;
        }
    }

    public async Task SetTokensAsync(TokenPair? tokens)
    {
        if (tokens is null) SecureStorage.Remove(KeyTokens);
        else await SecureStorage.SetAsync(KeyTokens, JsonSerializer.Serialize(tokens, Json.Options));
    }

    public async Task<bool> HasSessionAsync() => await GetTokensAsync() is not null;

    public async Task ClearAsync()
    {
        await SetTokensAsync(null);
        Me = null;
        Preferences.Remove(KeyCursor);
    }
}

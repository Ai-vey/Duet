using Duet.App.Services;
using Duet.Shared.Contracts;

namespace Duet.App.ViewModels;

/// <summary>Вход, первичная настройка owner и присоединение по инвайт-коду.</summary>
public partial class LoginViewModel(
    SessionStore session, DuetApi api, SyncService sync, RealtimeService realtime,
    IServiceProvider services) : ObservableObject
{
    [ObservableProperty] private string serverUrl = session.ServerUrl;
    [ObservableProperty] private string login = "";
    [ObservableProperty] private string displayName = "";
    [ObservableProperty] private string password = "";
    [ObservableProperty] private string inviteCode = "";
    [ObservableProperty] private string? error;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string mode = "login";

    public bool IsLoginMode => Mode == "login";
    public bool IsSetupMode => Mode == "setup";
    public bool IsInviteMode => Mode == "invite";
    public bool NeedsDisplayName => Mode is "setup" or "invite";
    public bool NeedsInviteCode => Mode == "invite";

    partial void OnModeChanged(string value)
    {
        OnPropertyChanged(nameof(IsLoginMode));
        OnPropertyChanged(nameof(IsSetupMode));
        OnPropertyChanged(nameof(IsInviteMode));
        OnPropertyChanged(nameof(NeedsDisplayName));
        OnPropertyChanged(nameof(NeedsInviteCode));
        Error = null;
    }

    [RelayCommand]
    private void SetMode(string mode) => Mode = mode;

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (IsBusy) return;
        Error = null;
        if (string.IsNullOrWhiteSpace(ServerUrl) || string.IsNullOrWhiteSpace(Login) || string.IsNullOrWhiteSpace(Password))
        {
            Error = "Заполните адрес сервера, логин и пароль.";
            return;
        }

        IsBusy = true;
        try
        {
            session.ServerUrl = ServerUrl;
            TokenPair? tokens = Mode switch
            {
                "setup" => await api.SetupAsync(new SetupRequest(Login.Trim(), DisplayName.Trim(), Password, session.DeviceId)),
                "invite" => (await api.AcceptAsync(new PairAcceptRequest(
                    InviteCode.Trim(), Login.Trim(), DisplayName.Trim(), Password, session.DeviceId)))?.Tokens,
                _ => await api.LoginAsync(new LoginRequest(Login.Trim(), Password, session.DeviceId))
            };
            if (tokens is null)
            {
                Error = "Сервер не вернул токены.";
                return;
            }

            await session.SetTokensAsync(tokens);
            api.Client.ResetSessionExpired();
            session.Me = await api.MeAsync();
            await realtime.StartAsync();
            try { await sync.PullAsync(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Первая синхронизация: {ex.Message}"); }
            ThemeManager.SetRoot(services.GetRequiredService<AppShell>());
        }
        catch (ApiException ex)
        {
            Error = ex.Message;
        }
        catch (TaskCanceledException)
        {
            Error = "Сервер не ответил вовремя.";
        }
        catch (Exception)
        {
            Error = "Сервер недоступен. Проверьте адрес и сеть.";
        }
        finally { IsBusy = false; }
    }
}

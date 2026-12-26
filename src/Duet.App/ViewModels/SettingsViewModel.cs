using Duet.App.Services;
using Duet.Shared.Contracts;

namespace Duet.App.ViewModels;

/// <summary>Настройки: тема, адрес сервера, инвайт, синхронизация и выход.</summary>
public partial class SettingsViewModel(
    SessionStore session, DuetApi api, SyncService sync, RealtimeService realtime,
    OutboxService outbox, IServiceProvider services) : ObservableObject
{
    public static readonly string[] Themes = ["system", "light", "dark"];
    private static readonly (string Value, string Label)[] ThemeLabels =
        [("system", "Система"), ("light", "Светлая"), ("dark", "Тёмная")];

    public string[] ThemeOptions => ThemeLabels.Select(x => x.Label).ToArray();

    public string SelectedThemeLabel
    {
        get => ThemeLabels.FirstOrDefault(x => x.Value == session.Theme).Label ?? "Система";
        set => SelectedTheme = ThemeLabels.FirstOrDefault(x => x.Label == value).Value ?? "system";
    }

    [ObservableProperty] private string selectedTheme = session.Theme;
    [ObservableProperty] private string serverUrl = session.ServerUrl;
    [ObservableProperty] private string? error;
    [ObservableProperty] private string? status;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private int pendingChanges;
    [ObservableProperty] private double storagePercent;
    [ObservableProperty] private string storageText = "Хранилище: загрузка…";
    [ObservableProperty] private bool storageWarning;

    public Color StorageColor => StoragePercent switch
    {
        >= 95 => Color.FromArgb("#D64550"),
        >= 80 => Color.FromArgb("#E88A4A"),
        _ => Color.FromArgb("#A5B4FC")
    };

    public string? UserName => session.Me?.DisplayName;
    public string? RoleLabel => session.Me?.Role == UserRole.Owner ? "Владелец" : "Партнёр";
    public string? CoupleState => session.Me?.CoupleStatus == CoupleStatus.Active ? "Пара активна" : "Ожидание партнёра";
    public bool IsOwner => session.Me?.Role == UserRole.Owner;

    partial void OnSelectedThemeChanged(string value)
    {
        session.Theme = value;
        ThemeManager.Apply(value);
    }

    public async Task RefreshPendingAsync()
    {
        PendingChanges = await outbox.PendingCountAsync();
        outbox.Changed -= OnOutboxChanged;
        outbox.Changed += OnOutboxChanged;
        await RefreshStorageAsync();
    }

    /// <summary>Отписка при уходе со страницы, чтобы не копить обработчики и не обновлять мёртвый UI.</summary>
    public void Detach() => outbox.Changed -= OnOutboxChanged;

    public async Task RefreshStorageAsync()
    {
        try
        {
            var q = await api.GetQuotaAsync();
            if (q is null || q.QuotaBytes <= 0) return;
            StoragePercent = Math.Clamp(100.0 * q.UsedBytes / q.QuotaBytes, 0, 100);
            StorageWarning = q.Warning || q.UploadBlocked;
            StorageText = q.UploadBlocked
                ? "Хранилище заполнено (95%) — загрузка заблокирована"
                : $"Занято {q.UsedBytes / (1024.0 * 1024):F1} МБ из {q.QuotaBytes / (1024.0 * 1024):F1} МБ ({StoragePercent:F0}%)";
            OnPropertyChanged(nameof(StorageColor));
        }
        catch (Exception) { StorageText = "Хранилище: нет связи с сервером"; }
    }

    private void OnOutboxChanged() => MainThread.BeginInvokeOnMainThread(() =>
        _ = UiGuard.RunAsync(async () => PendingChanges = await outbox.PendingCountAsync()));

    [RelayCommand]
    private async Task SaveServerAsync()
    {
        Error = null;
        Status = null;
        var url = Duet.Shared.ServerUrlRules.Normalize(ServerUrl);
        if (!Duet.Shared.ServerUrlRules.IsValid(url))
        {
            Error = "Некорректный адрес сервера. Пример: https://192.168.1.10:7266";
            ServerUrl = session.ServerUrl;
            return;
        }
        session.ServerUrl = url;
        await realtime.StopAsync();
        try
        {
            await realtime.StartAsync();
            await sync.PullAsync();
            Status = "Адрес сохранён.";
        }
        catch (Exception ex)
        {
            Status = "Адрес сохранён, сервер пока недоступен.";
            System.Diagnostics.Debug.WriteLine($"Проверка адреса: {ex.Message}");
        }
    }

    [RelayCommand]
    private async Task SyncNowAsync()
    {
        IsBusy = true;
        try { Status = await sync.PullAsync() ? "Синхронизировано." : "Нет связи с сервером."; }
        catch (Exception ex) { Status = "Нет связи с сервером."; System.Diagnostics.Debug.WriteLine($"Синхронизация: {ex.Message}"); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task CreateInviteAsync()
    {
        try
        {
            var invite = await api.CreateInviteAsync();
            if (invite is not null)
                await Shell.Current.DisplayAlertAsync("Инвайт для партнёра",
                    $"Код: {invite.Code}\nДействителен 24 часа, одноразовый.\n{invite.QrUrl}", "Готово");
        }
        catch (ApiException ex) { Error = ex.Message; }
        catch (Exception) { Error = "Нет связи с сервером."; }
    }

    [RelayCommand]
    private Task OpenCoupleFeaturesAsync() => UiGuard.NavigateAsync("couplefeatures");

    [RelayCommand]
    private async Task LogoutAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var tokens = await session.GetTokensAsync();
            if (tokens is not null)
            {
                try { await api.LogoutAsync(tokens.RefreshToken); }
                catch (Exception) { /* локальный выход всё равно выполняем */ }
            }
            Detach();
            session.SyncCursor = null;
            await App.ResetToLoginAsync(services);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Выход: {ex}");
        }
        finally { IsBusy = false; }
    }
}

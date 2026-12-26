using Duet.App.Pages;
using Duet.App.Services;
using Duet.App.ViewModels;

namespace Duet.App;

public partial class App : Application
{
    private readonly SessionStore _session;
    private readonly INotificationService _notifications;
    private static int _resetting;

    public App(SessionStore session, ApiClient api, INotificationService notifications)
    {
        InitializeComponent();
        _session = session;
        _notifications = notifications;
        api.SessionExpired += OnSessionExpired;

        // Глобальная страховка: необработанные ошибки логируются, а не остаются тихими падениями.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            System.Diagnostics.Debug.WriteLine($"Необработанное исключение: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            System.Diagnostics.Debug.WriteLine($"Необслуженная задача: {e.Exception}");
            e.SetObserved();
        };
        Connectivity.ConnectivityChanged += OnConnectivityChanged;
    }

    /// <summary>При истёкшем refresh возвращаем пользователя на экран входа вместо «нет связи».</summary>
    private async void OnSessionExpired()
    {
        var services = Handler?.MauiContext?.Services;
        if (services is null) return;
        await UiGuard.RunAsync(() => ResetToLoginAsync(services, "Сессия истекла — войдите снова."));
    }

    /// <summary>Полный сброс локального состояния при выходе или истечении сессии.</summary>
    public static async Task ResetToLoginAsync(IServiceProvider services, string? error = null)
    {
        if (Interlocked.Exchange(ref _resetting, 1) != 0) return;
        try
        {
            await services.GetRequiredService<RealtimeService>().StopAsync();
            var cache = services.GetRequiredService<LocalCache>();
            await cache.ClearAsync();
            await services.GetRequiredService<SessionStore>().ClearAsync();
            var login = services.GetRequiredService<LoginPage>();
            if (login.BindingContext is LoginViewModel vm) vm.Error = error;
            ThemeManager.SetRoot(CreateLoginRoot(login));
        }
        finally { Interlocked.Exchange(ref _resetting, 0); }
    }

    /// <summary>Смена Wi-Fi / мобильной сети / VPN: поднимаем хаб и выгружаем outbox без выхода из аккаунта.</summary>
    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        _ = UiGuard.RunAsync(async () =>
        {
            if (!await _session.HasSessionAsync()) return;
            var services = Handler?.MauiContext?.Services;
            if (services is null) return;
            var realtime = services.GetRequiredService<RealtimeService>();
            if (!realtime.IsConnected) await realtime.StartAsync();
            await services.GetRequiredService<SyncService>().PullAsync();
        });
    }

    private static Page CreateLoginRoot(LoginPage login)
    {
        NavigationPage.SetHasNavigationBar(login, false);
        return new NavigationPage(login);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        ThemeManager.Apply(_session.Theme);
        var services = Handler?.MauiContext?.Services
            ?? throw new InvalidOperationException("Сервисы MAUI ещё не инициализированы.");
        return new Window(CreateLoginRoot(services.GetRequiredService<LoginPage>()));
    }

    /// <summary>
    /// SecureStorage на Android требует главный поток, поэтому проверку сессии нельзя
    /// блокировать в CreateWindow: выбираем корневую страницу асинхронно после старта.
    /// </summary>
    protected override async void OnStart()
    {
        base.OnStart();
        await UiGuard.RunAsync(StartSessionAsync);
    }

    protected override async void OnResume()
    {
        base.OnResume();
        await UiGuard.RunAsync(StartSessionAsync);
    }

    private async Task StartSessionAsync()
    {
        var services = Handler?.MauiContext?.Services;
        if (services is null) return;
        await _notifications.InitializeAsync();
        if (!await _session.HasSessionAsync()) return;
        if (Windows.Count > 0 && Windows[0].Page is not AppShell)
            ThemeManager.SetRoot(services.GetRequiredService<AppShell>());
        // Сеть не должна задерживать показ интерфейса: хаб и синхронизация поднимаются фоном.
        _ = UiGuard.RunAsync(async () =>
        {
            await services.GetRequiredService<RealtimeService>().StartAsync();
            await services.GetRequiredService<SyncService>().PullAsync();
        });
    }
}

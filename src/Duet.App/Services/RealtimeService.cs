using Duet.Shared;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.SignalR.Client;

namespace Duet.App.Services;

/// <summary>SignalR /hubs/duet: JWT через access_token, авто-reconnect, тикл на дельта-синхронизацию и уведомления.</summary>
public sealed class RealtimeService(
    SessionStore session, SyncService sync, LocalCache cache, INotificationService notifications) : IAsyncDisposable
{
    private readonly SemaphoreSlim _startLock = new(1, 1);
    private CancellationTokenSource _lifetime = new();
    private HubConnection? _hub;
    private int _generation;

    /// <summary>Планировщик изменён (событие хаба или синхронизация).</summary>
    public event Action? PlannerChanged;

    /// <summary>Сообщение чата получено/изменено/удалено.</summary>
    public event Action? ChatChanged;

    /// <summary>Обновлён шаринг цикла или квота хранилища.</summary>
    public event Action? CycleOrQuotaChanged;

    /// <summary>Изменения парных фич (списки, годовщины, стрики, объятия, дайджест, капсула).</summary>
    public event Action? CoupleFeaturesChanged;

    /// <summary>Журнал трат пары изменён.</summary>
    public event Action? BudgetChanged;

    public bool IsConnected => _hub?.State == HubConnectionState.Connected;

    public async Task StartAsync(CancellationToken ct = default)
    {
        await _startLock.WaitAsync(ct);
        try
        {
            var gen = Interlocked.Increment(ref _generation);
            await DisposeHubAsync();
            var tokens = await session.GetTokensAsync();
            if (tokens is null) return;
            var baseUrl = session.ServerUrl;
            if (!ServerUrlRules.IsValid(baseUrl)) return;

            var lifetime = _lifetime;
            var hub = new HubConnectionBuilder()
                .WithUrl($"{baseUrl}{ApiRoutes.Hub}", options =>
                {
                    // Токен читается при каждом подключении/реконнекте: авто-refresh не рвёт хаб.
                    options.AccessTokenProvider = async () =>
                    {
                        try { return (await session.GetTokensAsync())?.AccessToken; }
                        catch { return null; }
                    };
#if DEBUG
                    // Self-signed dev-сертификат Kestrel на физическом телефоне (только DEBUG).
                    options.HttpMessageHandlerFactory = _ => new HttpClientHandler
                    {
                        ServerCertificateCustomValidationCallback =
                            HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
                    };
#endif
                })
                .WithAutomaticReconnect()
                .Build();
            _hub = hub;

            hub.On<TaskDto>(HubMethods.TaskChanged, task => UiGuard.RunAsync(async () =>
            {
                await cache.UpsertTaskAsync(task);
                PlannerChanged?.Invoke();
                await SafePullAsync();
            }));
            hub.On<EventDto>(HubMethods.EventChanged, evt => UiGuard.RunAsync(async () =>
            {
                await cache.UpsertEventAsync(evt);
                PlannerChanged?.Invoke();
                await SafePullAsync();
            }));
            hub.On<MessageDto>(HubMethods.MessageReceived, _ => ChatChanged?.Invoke());
            hub.On<MessageDto>(HubMethods.MessageEdited, _ => ChatChanged?.Invoke());
            hub.On<MessageDeletedEvent>(HubMethods.MessageDeleted, _ => ChatChanged?.Invoke());
            hub.On<ReactionChangedEvent>(HubMethods.ReactionChanged, _ => ChatChanged?.Invoke());
            hub.On<CycleShareDto>(HubMethods.CycleShareUpdated, _ => CycleOrQuotaChanged?.Invoke());
            hub.On<QuotaWarningEvent>(HubMethods.QuotaWarning, _ => CycleOrQuotaChanged?.Invoke());
            foreach (var method in new[]
            {
                HubMethods.ListChanged, HubMethods.AnniversaryChanged, HubMethods.HugReceived,
                HubMethods.StreakChanged, HubMethods.DigestReady, HubMethods.CapsuleChanged
            })
                hub.On<CoupleFeatureChangedEvent>(method, _ => CoupleFeaturesChanged?.Invoke());
            hub.On<CoupleFeatureChangedEvent>(HubMethods.ExpenseChanged, _ => BudgetChanged?.Invoke());
            hub.On<PartnerNotificationEvent>(HubMethods.PartnerNotification, evt =>
            {
                if (evt.SenderId == session.Me?.Id) return;
                _ = UiGuard.RunAsync(() => notifications.ShowPartnerAsync(evt.Kind));
            });
            hub.Reconnected += _ => UiGuard.RunAsync(async () =>
            {
                await SafePullAsync();
                ChatChanged?.Invoke();
                BudgetChanged?.Invoke();
            });
            hub.Closed += exception =>
            {
                System.Diagnostics.Debug.WriteLine($"SignalR закрыт: {exception?.Message}");
                if (gen == _generation) _ = ReconnectLoopAsync(gen, lifetime.Token);
                return Task.CompletedTask;
            };

            // Первая попытка не блокирует запуск приложения: при отсутствии сети ретрай идёт фоном.
            try { await hub.StartAsync(lifetime.Token); }
            catch (OperationCanceledException) when (lifetime.Token.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SignalR старт: {ex.Message}");
                _ = ReconnectLoopAsync(gen, lifetime.Token);
            }
        }
        finally { _startLock.Release(); }
    }

    /// <summary>Повторные попытки после закрытия или неудачного старта, пока сессия жива.</summary>
    private async Task ConnectWithBackoffAsync(HubConnection hub, CancellationToken ct)
    {
        var delay = TimeSpan.FromSeconds(2);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (hub.State == HubConnectionState.Disconnected)
                    await hub.StartAsync(ct);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"SignalR ретрай: {ex.Message}");
            }
            try { await Task.Delay(delay, ct); }
            catch (OperationCanceledException) { return; }
            delay = delay < TimeSpan.FromSeconds(30)
                ? TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30))
                : TimeSpan.FromSeconds(30);
        }
    }

    private async Task ReconnectLoopAsync(int generation, CancellationToken ct)
    {
        await _startLock.WaitAsync(ct);
        try
        {
            if (generation != _generation || ct.IsCancellationRequested) return;
            var hub = _hub;
            if (hub is null) return;
            await ConnectWithBackoffAsync(hub, ct);
        }
        catch (OperationCanceledException) { /* остановка */ }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"SignalR рестарт: {ex.Message}"); }
        finally { _startLock.Release(); }
    }

    private async Task SafePullAsync()
    {
        try { await sync.PullAsync(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"SignalR синхронизация: {ex.Message}"); }
    }

    public async Task StopAsync()
    {
        Interlocked.Increment(ref _generation);
        var old = _lifetime;
        _lifetime = new CancellationTokenSource();
        old.Cancel();
        old.Dispose();
        await _startLock.WaitAsync();
        try { await DisposeHubAsync(); }
        finally { _startLock.Release(); }
    }

    private async Task DisposeHubAsync()
    {
        if (_hub is not null)
        {
            try { await _hub.DisposeAsync(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"SignalR остановка: {ex.Message}"); }
            _hub = null;
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}

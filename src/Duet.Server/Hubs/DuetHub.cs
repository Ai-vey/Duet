using Duet.Server.Common;
using Duet.Server.Data;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Duet.Server.Hubs;

/// <summary>Хаб пары. Доступ по JWT access_token (?access_token=), группа — couple:{coupleId}.</summary>
[Authorize]
public sealed class DuetHub(DuetDbContext db) : Hub
{
    public static string Group(Guid coupleId) => $"couple:{coupleId}";

    /// <summary>Data-only уведомление паре; клиент отфильтровывает автора действия по SenderId.</summary>
    public static Task NotifyPartnerAsync(IHubContext<DuetHub> hub, Guid coupleId, string kind,
        Guid senderId, CancellationToken ct = default) =>
        hub.Clients.Group(Group(coupleId)).SendAsync(
            HubMethods.PartnerNotification,
            new PartnerNotificationEvent(kind, senderId, DateTimeOffset.UtcNow), ct);

    public override async Task OnConnectedAsync()
    {
        var userId = Context.User!.UserId();
        var coupleId = Context.User!.CoupleId();
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(coupleId));

        var now = DateTimeOffset.UtcNow;
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == userId, Context.ConnectionAborted);
        if (user is not null)
        {
            user.LastSeenAt = now;
            await db.SaveChangesAsync(Context.ConnectionAborted);
        }

        await SafePresenceAsync(HubMethods.PresenceChanged,
            new PresenceChangedEvent(userId, true, now));
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = Context.User!.UserId();
        var coupleId = Context.User!.CoupleId();
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(coupleId));
        await SafePresenceAsync(HubMethods.PresenceChanged,
            new PresenceChangedEvent(userId, false, DateTimeOffset.UtcNow));
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>Резкое отключение клиента не должно ломать dispatch хаба.</summary>
    private async Task SafePresenceAsync(string method, object payload)
    {
        try
        {
            await Clients.OthersInGroup(Group(Context.User!.CoupleId()))
                .SendAsync(method, payload, CancellationToken.None);
        }
        catch (Exception ex) when (ex is OperationCanceledException or System.IO.IOException)
        {
            // Клиент уже отключился — presence никому не нужен.
        }
    }

    /// <summary>Эфемерный индикатор набора текста (не сохраняется в БД).</summary>
    public async Task Typing(bool isTyping)
    {
        var userId = Context.User!.UserId();
        var coupleId = Context.User!.CoupleId();
        await Clients.OthersInGroup(Group(coupleId)).SendAsync(
            HubMethods.Typing, new TypingEvent(userId, isTyping));
    }
}

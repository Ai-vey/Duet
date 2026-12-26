using System.Text.Json;
using Duet.Shared.Contracts;

namespace Duet.App.Services;

/// <summary>Дельта-синхронизация по курсору change_log.id; применяет изменения в SQLite-кеш.</summary>
public sealed class SyncService(DuetApi api, LocalCache cache, SessionStore session, OutboxService outbox)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Кеш обновлён — UI перечитывает данные.</summary>
    public event Action? Changed;

    public async Task<bool> PullAsync(CancellationToken ct = default)
    {
        if (!await _gate.WaitAsync(0, ct)) return false;
        try
        {
            await outbox.FlushAsync(api.Client, ct);
            var cursor = session.SyncCursor;
            while (true)
            {
                SyncEnvelope? envelope;
                try
                {
                    envelope = await api.SyncAsync(cursor, ct);
                }
                catch (ApiException ex) when (ex.Code == ProblemCodes.ValidationFailed && cursor is not null)
                {
                    // Курсор устарел (например, после пересоздания БД) — начинаем сначала.
                    cursor = null;
                    session.SyncCursor = null;
                    continue;
                }
                if (envelope is null) return false;

                foreach (var change in envelope.Changes)
                    await ApplyAsync(change);

                cursor = envelope.Cursor;
                session.SyncCursor = cursor;
                if (!envelope.HasMore) break;
            }
            Changed?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Синхронизация: {ex.Message}");
            return false;
        }
        finally { _gate.Release(); }
    }

    private async Task ApplyAsync(SyncChange change)
    {
        switch (change.EntityType)
        {
            case SyncEntityType.Task:
                if (change.Op == SyncOperation.Delete)
                    await cache.MarkTaskDeletedAsync(change.EntityId);
                else if (Deserialize<TaskDto>(change.Payload) is { } task)
                    await cache.UpsertTaskAsync(task);
                break;
            case SyncEntityType.Event:
                if (change.Op == SyncOperation.Delete)
                    await cache.MarkEventDeletedAsync(change.EntityId);
                else if (Deserialize<EventDto>(change.Payload) is { } evt)
                    await cache.UpsertEventAsync(evt);
                break;
            // Остальные типы (чат, цикл) подключаются в следующих фазах.
        }
    }

    private static T? Deserialize<T>(object? payload) where T : class =>
        payload is JsonElement element ? element.Deserialize<T>(Json.Options) : payload as T;
}

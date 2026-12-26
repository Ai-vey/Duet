using System.Text.Json;
using Duet.Shared.Contracts;
using Duet.Shared.Sync;
using SQLite;

namespace Duet.App.Services;

[Table("tasks")]
public sealed class CachedTask
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Json { get; set; } = "";
    public long Version { get; set; }
    public bool Deleted { get; set; }
}

[Table("events")]
public sealed class CachedEvent
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Json { get; set; } = "";
    public long Version { get; set; }
    public bool Deleted { get; set; }
}

[Table("outbox")]
public sealed class CachedOutboxOperation
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Method { get; set; } = "";
    public string Route { get; set; } = "";
    public string? BodyJson { get; set; }
    public string? IdempotencyKey { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? LastError { get; set; }
    public string? ServerUrl { get; set; }
}

/// <summary>SQLite-кеш планировщика: чтение работает офлайн, запись — через API или outbox.</summary>
public sealed class LocalCache
{
    private readonly SQLiteAsyncConnection _db;
    private readonly SemaphoreSlim _enqueueLock = new(1, 1);

    public LocalCache()
    {
        var path = Path.Combine(FileSystem.AppDataDirectory, "duet-cache.db3");
        _db = new SQLiteAsyncConnection(path);
        _db.CreateTableAsync<CachedTask>().GetAwaiter().GetResult();
        _db.CreateTableAsync<CachedEvent>().GetAwaiter().GetResult();
        _db.CreateTableAsync<CachedOutboxOperation>().GetAwaiter().GetResult();
        var hasServerUrl = _db.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM pragma_table_info('outbox') WHERE name = 'ServerUrl'")
            .GetAwaiter().GetResult();
        if (hasServerUrl == 0)
            _db.ExecuteAsync("ALTER TABLE outbox ADD COLUMN ServerUrl TEXT NULL")
                .GetAwaiter().GetResult();
    }

    public Task UpsertTaskAsync(TaskDto task) => _db.InsertOrReplaceAsync(new CachedTask
    {
        Id = task.Id.ToString(),
        Json = JsonSerializer.Serialize(task, Json.Options),
        Version = task.Version,
        Deleted = task.DeletedAt is not null
    });

    public async Task MarkTaskDeletedAsync(Guid id)
    {
        if (await _db.FindAsync<CachedTask>(id.ToString()) is { } row)
        {
            row.Deleted = true;
            await _db.UpdateAsync(row);
        }
    }

    public async Task<IReadOnlyList<TaskDto>> GetTasksAsync() =>
        (await _db.Table<CachedTask>().Where(x => !x.Deleted).ToListAsync())
        .Select(x => JsonSerializer.Deserialize<TaskDto>(x.Json, Json.Options)!)
        .ToList();

    public Task UpsertEventAsync(EventDto evt) => _db.InsertOrReplaceAsync(new CachedEvent
    {
        Id = evt.Id.ToString(),
        Json = JsonSerializer.Serialize(evt, Json.Options),
        Version = evt.Version,
        Deleted = evt.DeletedAt is not null
    });

    public async Task MarkEventDeletedAsync(Guid id)
    {
        if (await _db.FindAsync<CachedEvent>(id.ToString()) is { } row)
        {
            row.Deleted = true;
            await _db.UpdateAsync(row);
        }
    }

    public async Task<IReadOnlyList<EventDto>> GetEventsAsync() =>
        (await _db.Table<CachedEvent>().Where(x => !x.Deleted).ToListAsync())
        .Select(x => JsonSerializer.Deserialize<EventDto>(x.Json, Json.Options)!)
        .ToList();

    public async Task<int> OutboxCountAsync() => await _db.Table<CachedOutboxOperation>().CountAsync();

    public async Task<IReadOnlyList<OutboxEnvelope>> GetOutboxAsync() =>
        (await _db.Table<CachedOutboxOperation>().OrderBy(x => x.CreatedAt).ToListAsync())
        .Select(x => new OutboxEnvelope(
            Guid.Parse(x.Id), x.Method, x.Route, x.BodyJson, x.IdempotencyKey,
            x.Attempts, x.CreatedAt, x.LastError, x.ServerUrl))
        .ToList();

    public async Task EnqueueOutboxAsync(OutboxEnvelope op)
    {
        await _enqueueLock.WaitAsync();
        try
        {
            await _db.RunInTransactionAsync(conn =>
            {
                var rows = conn.Table<CachedOutboxOperation>().ToList();
                var existing = rows.Select(x => new OutboxEnvelope(
                    Guid.Parse(x.Id), x.Method, x.Route, x.BodyJson, x.IdempotencyKey,
                    x.Attempts, x.CreatedAt, x.LastError, x.ServerUrl)).ToList();
                var keep = OutboxQueue.Dedupe(existing, op);
                var keepIds = keep.Select(x => x.Id.ToString("N")).ToHashSet();
                foreach (var row in rows)
                    if (!keepIds.Contains(row.Id)) conn.Delete(row);
                foreach (var item in keep)
                    conn.InsertOrReplace(ToRow(item));
            });
        }
        finally { _enqueueLock.Release(); }
    }

    public Task UpdateOutboxAsync(OutboxEnvelope op) =>
        _db.InsertOrReplaceAsync(ToRow(op));

    public Task RemoveOutboxAsync(Guid id) =>
        _db.DeleteAsync<CachedOutboxOperation>(id.ToString());

    public async Task ClearAsync()
    {
        await _db.DeleteAllAsync<CachedTask>();
        await _db.DeleteAllAsync<CachedEvent>();
        await _db.DeleteAllAsync<CachedOutboxOperation>();
    }

    private static CachedOutboxOperation ToRow(OutboxEnvelope op) => new()
    {
        Id = op.Id.ToString("N"),
        Method = op.Method,
        Route = op.Route,
        BodyJson = op.BodyJson,
        IdempotencyKey = op.IdempotencyKey,
        Attempts = op.Attempts,
        CreatedAt = op.CreatedAt,
        LastError = op.LastError,
        ServerUrl = op.ServerUrl
    };
}

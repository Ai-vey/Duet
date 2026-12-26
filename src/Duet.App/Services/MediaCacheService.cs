using Duet.Shared.Contracts;

namespace Duet.App.Services;

/// <summary>Кеш байтов вложений с одним запросом на каждый идентификатор.</summary>
public sealed class MediaCacheService(DuetApi api)
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, byte[]> _cache = [];
    private readonly Dictionary<Guid, Task<byte[]?>> _pending = [];
    private const int MaxCached = 64;

    public bool TryGet(Guid id, out byte[] bytes)
    {
        lock (_gate) return _cache.TryGetValue(id, out bytes!);
    }

    public Task<byte[]?> GetAsync(Guid id)
    {
        lock (_gate)
        {
            if (_cache.TryGetValue(id, out var cached)) return Task.FromResult<byte[]?>(cached);
            if (_pending.TryGetValue(id, out var existing)) return existing;
        }

        var task = LoadAsync(id);
        lock (_gate) _pending[id] = task;
        return task;
    }

    private async Task<byte[]?> LoadAsync(Guid id)
    {
        try
        {
            var bytes = await api.GetMediaContentAsync(id);
            lock (_gate)
            {
                if (_cache.Count >= MaxCached)
                    _cache.Remove(_cache.Keys.First());
                _cache[id] = bytes;
            }
            return bytes;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            lock (_gate) _pending.Remove(id);
        }
    }
}

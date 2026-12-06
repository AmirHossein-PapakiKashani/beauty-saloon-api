using BarberSalon.Application.Salons.Interfaces;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;

namespace BarberSalon.Infrastructure.Caching;

/// <summary>
/// In-memory cache implementation for salons:* keys supporting prefix-wide invalidation.
/// </summary>
public sealed class MemorySalonCache : ISalonCache, IDisposable
{
    private readonly IMemoryCache _cache;
    private readonly Lock _tokenLock = new();
    private CancellationTokenSource _resetTokenSource = new();

    public MemorySalonCache(IMemoryCache cache)
    {
        _cache = cache;
    }

    public T? Get<T>(string key) where T : class
    {
        return _cache.TryGetValue(key, out T? value) ? value : null;
    }

    public void Set<T>(string key, T value, TimeSpan ttl) where T : class
    {
        CancellationTokenSource currentCts;
        lock (_tokenLock)
        {
            currentCts = _resetTokenSource;
        }

        var options = new MemoryCacheEntryOptions()
            .SetAbsoluteExpiration(ttl)
            .AddExpirationToken(new CancellationChangeToken(currentCts.Token));

        _cache.Set(key, value, options);
    }

    public void InvalidateAll()
    {
        CancellationTokenSource oldCts;
        lock (_tokenLock)
        {
            oldCts = _resetTokenSource;
            _resetTokenSource = new CancellationTokenSource();
        }

        try
        {
            oldCts.Cancel();
        }
        finally
        {
            oldCts.Dispose();
        }
    }

    public void Dispose()
    {
        _resetTokenSource.Dispose();
    }
}

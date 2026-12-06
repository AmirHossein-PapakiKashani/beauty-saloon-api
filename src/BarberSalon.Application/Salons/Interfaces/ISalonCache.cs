namespace BarberSalon.Application.Salons.Interfaces;

/// <summary>
/// Cache abstraction for salon directory and detail read models (key prefix: salons:*).
/// </summary>
public interface ISalonCache
{
    /// <summary>Attempts to read a cached value by key.</summary>
    T? Get<T>(string key) where T : class;

    /// <summary>Stores a value under the given salons:* cache key.</summary>
    void Set<T>(string key, T value, TimeSpan ttl) where T : class;

    /// <summary>Invalidates all cached entries matching salons:*.</summary>
    void InvalidateAll();
}

using Microsoft.Extensions.Caching.Distributed;
using System.Diagnostics;
using System.Text.Json;

namespace UrlShortener.WebApi.Extensions;

public static class CacheAside
{
    public static async Task<T?> GetOrCreateAsync<T>(
        this IDistributedCache cache, 
        string key, 
        Func<CancellationToken, Task<T?>> factory,
        DistributedCacheEntryOptions options = null,
        CancellationToken cancellationToken = default)
    {
        var cachedValue = await cache.GetStringAsync(key, cancellationToken);
        T? value;
        if (!string.IsNullOrWhiteSpace(cachedValue))
        {
            value = JsonSerializer.Deserialize<T>(cachedValue);
            if (value is not null)
            {
                return value;
            }
        }

        var hasLock = await semaphore.WaitAsync(100); // Unfortunately locks on all keys. Ideally should lock against a single key as this is the contendeed resource
        if (!hasLock)
        {
            return default;
        }

        try
        {
            cachedValue = await cache.GetStringAsync(key, cancellationToken); // check if another thread has put a value in the cache.
            if (!string.IsNullOrWhiteSpace(cachedValue))
            {
                value = JsonSerializer.Deserialize<T>(cachedValue);
                if (value is not null)
                {
                    return value;
                }
            }

            value = await factory(cancellationToken);
            if (value is null)
            {
                return default;
            }

            await cache.SetStringAsync(key, JsonSerializer.Serialize(value), options ?? Default, cancellationToken);
        }
        finally
        {
            semaphore.Release();
        }

        return value;
    }

    private static readonly SemaphoreSlim semaphore = new(1, 1);

    private static readonly DistributedCacheEntryOptions Default = new() 
    { 
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
    };
}

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;

namespace ACLPlugins.Redis.Services;

/// <summary>
/// 包装 <see cref="IDistributedCache"/>（屏蔽 <see cref="IDisposable"/>），
/// 防止容器销毁时 <c>RedisCache.Dispose()</c> 越权提前关闭由 <see cref="IRedisService"/> 统一持有的共享连接。
/// </summary>
internal sealed class RedisCacheWrapper(IDistributedCache inner) : IDistributedCache
{
    private readonly IDistributedCache _inner = inner ?? throw new ArgumentNullException(nameof(inner));

    public byte[]? Get(string key) => _inner.Get(key);

    public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        => _inner.GetAsync(key, token);

    public void Refresh(string key) => _inner.Refresh(key);

    public Task RefreshAsync(string key, CancellationToken token = default)
        => _inner.RefreshAsync(key, token);

    public void Remove(string key) => _inner.Remove(key);

    public Task RemoveAsync(string key, CancellationToken token = default)
        => _inner.RemoveAsync(key, token);

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        => _inner.Set(key, value, options);

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        => _inner.SetAsync(key, value, options, token);
}

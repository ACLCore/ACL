using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ACLPlugins.Redis.Services;

public interface IRedisDatabaseFactory
{
    Task<IDatabase> CreateAsync(RedisOptions options);
}

public sealed class RedisDatabaseFactory : IRedisDatabaseFactory
{
    public async Task<IDatabase> CreateAsync(RedisOptions options)
    {
        var multiplexer = options.ConfigurationOptions != null
            ? await ConnectionMultiplexer.ConnectAsync(options.ConfigurationOptions).ConfigureAwait(false)
            : await ConnectionMultiplexer.ConnectAsync(options.Configuration!).ConfigureAwait(false);
        return multiplexer.GetDatabase();
    }
}

public sealed class RedisService : IRedisService, IAsyncDisposable, IDisposable
{
    private readonly IRedisDatabaseFactory _factory;
    private readonly RedisOptions _options;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private volatile IDatabase? _database;
    private int _disposed;

    public RedisService(IRedisDatabaseFactory factory, IOptions<RedisOptions> options)
    {
        _factory = factory;
        _options = options.Value;
    }

    public IConnectionMultiplexer? Connection => _database?.Multiplexer;
    public string InstancePrefix => _options.InstancePrefix;
    public IDatabase? Database => _database;

    public async Task ConnectAsync()
    {
        if (_database != null || Volatile.Read(ref _disposed) != 0) return;

        await _connectLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_database != null || Volatile.Read(ref _disposed) != 0) return;
            _database = await _factory.CreateAsync(_options).ConfigureAwait(false);
        }
        finally
        {
            _connectLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        IConnectionMultiplexer? conn;
        await _connectLock.WaitAsync().ConfigureAwait(false);
        try
        {
            conn = _database?.Multiplexer;
            _database = null;
        }
        finally
        {
            _connectLock.Release();
        }

        if (conn != null)
        {
            await conn.DisposeAsync().ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        IConnectionMultiplexer? conn;
        _connectLock.Wait();
        try
        {
            conn = _database?.Multiplexer;
            _database = null;
        }
        finally
        {
            _connectLock.Release();
        }

        conn?.Dispose();
    }
}

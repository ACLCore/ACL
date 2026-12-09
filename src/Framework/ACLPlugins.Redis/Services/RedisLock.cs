using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Locking;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace ACLPlugins.Redis.Services;

public sealed class RedisLock : IDistributedLock
{
    private readonly IRedisService _redis;
    private readonly ILogger<RedisLock> _logger;
    private readonly string _ownerId;
    private readonly string _prefix;

    public RedisLock(IRedisService redis, ILogger<RedisLock> logger)
    {
        _redis = redis;
        _logger = logger;
        _ownerId = $"{Dns.GetHostName()}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        _prefix = $"{redis.InstancePrefix}lock:";
    }

    public async Task<(ILocker? Locker, bool Locked)> TryAcquireLockAsync(
        string key,
        TimeSpan timeout,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (timeout < TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "Timeout must be non-negative or Timeout.InfiniteTimeSpan.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var db = _redis.Database;
        if (db == null)
        {
            try
            {
                await _redis.ConnectAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "连接 Redis 失败，无法获取锁 {LockKey}", _prefix + key);
                throw new DistributedLockUnavailableException($"Redis 不可用，无法获取锁 '{key}'。", ex);
            }

            db = _redis.Database;
            if (db == null)
            {
                _logger.LogError("Redis 未连接，无法获取锁 {LockKey}", _prefix + key);
                throw new DistributedLockUnavailableException($"Redis 未连接，无法获取锁 '{key}'。");
            }
        }

        var expiry = expiration ?? TimeSpan.FromSeconds(30);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var hasTimeout = timeout != TimeSpan.MaxValue && timeout != Timeout.InfiniteTimeSpan;
        if (hasTimeout && timeout > TimeSpan.Zero)
        {
            cts.CancelAfter(timeout);
        }

        var attempt = 0;
        do
        {
            var token = $"{_ownerId}:{Guid.NewGuid():N}";
            try
            {
                if (await db.LockTakeAsync(_prefix + key, token, expiry).ConfigureAwait(false))
                {
                    return (new RedisLocker(db, _prefix + key, token, expiry, _logger), true);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "获取 Redis 锁 {LockKey} 异常", _prefix + key);
                throw new DistributedLockUnavailableException($"获取 Redis 锁 '{key}' 时发生存储异常。", ex);
            }

            if (hasTimeout && timeout <= TimeSpan.Zero)
            {
                break;
            }

            try
            {
                var delayMs = Math.Min(25 * (1 << Math.Min(attempt++, 5)), 500);
                await Task.Delay(delayMs, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                break;
            }
        } while (!cts.IsCancellationRequested);

        cancellationToken.ThrowIfCancellationRequested();
        return (null, false);
    }

    private sealed class RedisLocker : ILocker
    {
        private readonly IDatabase _db;
        private readonly string _fullKey;
        private readonly string _token;
        private readonly TimeSpan _expiry;
        private readonly ILogger _logger;
        private readonly CancellationTokenSource _watchdogCts = new();
        private readonly Task _watchdogTask;
        private int _released;

        public RedisLocker(IDatabase db, string fullKey, string token, TimeSpan expiry, ILogger logger)
        {
            _db = db;
            _fullKey = fullKey;
            _token = token;
            _expiry = expiry;
            _logger = logger;
            _watchdogTask = RunWatchdogAsync();
        }

        private async Task RunWatchdogAsync()
        {
            var interval = TimeSpan.FromMilliseconds(Math.Max(50, _expiry.TotalMilliseconds / 3));
            while (!_watchdogCts.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(interval, _watchdogCts.Token).ConfigureAwait(false);
                    var extended = await _db.LockExtendAsync(_fullKey, _token, _expiry).ConfigureAwait(false);
                    if (!extended)
                    {
                        _logger.LogWarning("Redis 锁 {LockKey} 续期返回 false（锁可能已过期或被外部释放），停止看门狗。", _fullKey);
                        break;
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "续期 Redis 锁 {LockKey} 失败", _fullKey);
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;

            _watchdogCts.Cancel();
            try
            {
                await _watchdogTask.ConfigureAwait(false);
            }
            catch
            {
            }
            finally
            {
                _watchdogCts.Dispose();
            }

            try
            {
                await _db.LockReleaseAsync(_fullKey, _token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "释放 Redis 锁 {LockKey} 失败", _fullKey);
            }
        }
    }
}

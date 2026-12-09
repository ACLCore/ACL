using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Abstractions.Locking;

public interface ILocker : IAsyncDisposable
{
}

public sealed class DistributedLockUnavailableException : Exception
{
    public DistributedLockUnavailableException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

public interface IDistributedLock
{
    Task<(ILocker? Locker, bool Locked)> TryAcquireLockAsync(
        string key,
        TimeSpan timeout,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default);
}

public static class DistributedLockExtensions
{
    /// <summary>
    /// 阻塞等待直到获取锁（单机走进程内互斥，分布式走 Redis）。
    /// </summary>
    public static async Task<ILocker> AcquireLockAsync(
        this IDistributedLock distributedLock,
        string key,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        var (locker, locked) = await distributedLock
            .TryAcquireLockAsync(key, Timeout.InfiniteTimeSpan, expiration, cancellationToken)
            .ConfigureAwait(false);

        if (!locked || locker == null)
        {
            throw new TimeoutException($"Failed to acquire lock '{key}'.");
        }

        return locker;
    }
}

/// <summary>
/// 单机进程内锁默认实现（按 key 引用计数，释放后自动清理，避免动态 key 导致内存增长）。
/// </summary>
public sealed class LocalDistributedLock : IDistributedLock
{
    private readonly object _gate = new();
    private readonly Dictionary<string, RefCountedSemaphore> _locks = new(StringComparer.Ordinal);

    public int ActiveKeyCount
    {
        get
        {
            lock (_gate) return _locks.Count;
        }
    }

    public async Task<(ILocker? Locker, bool Locked)> TryAcquireLockAsync(
        string key,
        TimeSpan timeout,
        TimeSpan? expiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var waitTimeout = timeout == TimeSpan.MaxValue ? Timeout.InfiniteTimeSpan : timeout;
        var entry = Rent(key);
        var acquired = false;
        try
        {
            acquired = await entry.Semaphore.WaitAsync(waitTimeout, cancellationToken).ConfigureAwait(false);
            if (!acquired)
            {
                Return(key, entry, releaseSemaphore: false);
                return (null, false);
            }

            return (new LocalLocker(this, key, entry), true);
        }
        catch
        {
            Return(key, entry, releaseSemaphore: acquired);
            throw;
        }
    }

    private RefCountedSemaphore Rent(string key)
    {
        lock (_gate)
        {
            if (!_locks.TryGetValue(key, out var entry))
            {
                entry = new RefCountedSemaphore();
                _locks[key] = entry;
            }
            entry.RefCount++;
            return entry;
        }
    }

    private void Return(string key, RefCountedSemaphore entry, bool releaseSemaphore)
    {
        if (releaseSemaphore)
        {
            entry.Semaphore.Release();
        }

        lock (_gate)
        {
            entry.RefCount--;
            if (entry.RefCount == 0 && _locks.TryGetValue(key, out var current) && ReferenceEquals(current, entry))
            {
                _locks.Remove(key);
                entry.Semaphore.Dispose();
            }
        }
    }

    private sealed class RefCountedSemaphore
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public int RefCount;
    }

    private sealed class LocalLocker(LocalDistributedLock owner, string key, RefCountedSemaphore entry) : ILocker
    {
        private int _released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.Return(key, entry, releaseSemaphore: true);
            }
            return ValueTask.CompletedTask;
        }
    }
}

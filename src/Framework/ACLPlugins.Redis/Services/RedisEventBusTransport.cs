using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Events;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace ACLPlugins.Redis.Services;

/// <summary>
/// 基于 Redis Streams + 消费者组实现的分布式事件总线传输层。
/// 语义与 RabbitMQ 一致：集群内竞争消费、单条事件仅处理一次、成功后 XACK，
/// 异常或崩溃通过 XAUTOCLAIM 接管重投，超过重试上限的毒丸消息转入死信 Stream（:dlq）避免阻塞队列。
/// </summary>
public sealed class RedisEventBusTransport : IEventBusTransport
{
    private const string FieldType = "type";
    private const string FieldPayload = "payload";
    private const string FieldOriginalId = "original_id";
    private const string FieldError = "error";
    private const string DefaultGroupName = "acl-eventbus-group";
    private const int MaxStreamLength = 100_000;
    private const int MaxDeadLetterLength = 10_000;

    private readonly IRedisService _redis;
    private readonly ILogger<RedisEventBusTransport> _logger;
    private readonly string _streamKey;
    private readonly string _dlqStreamKey;
    private readonly string _groupName;
    private readonly string _consumerName;
    private readonly TimeSpan _claimIdleTime;
    private readonly TimeSpan _pollDelay;
    private readonly int _maxRetries;

    public RedisEventBusTransport(
        IRedisService redis,
        ILogger<RedisEventBusTransport> logger,
        string? groupName = null,
        TimeSpan? claimIdleTime = null,
        TimeSpan? pollDelay = null,
        int maxRetries = 5)
    {
        _redis = redis;
        _logger = logger;
        _streamKey = $"{redis.InstancePrefix}eventbus:stream";
        _dlqStreamKey = $"{_streamKey}:dlq";
        _groupName = string.IsNullOrWhiteSpace(groupName) ? DefaultGroupName : groupName;
        _consumerName = $"{Dns.GetHostName()}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        _claimIdleTime = claimIdleTime ?? TimeSpan.FromSeconds(60);
        _pollDelay = pollDelay ?? TimeSpan.FromMilliseconds(100);
        _maxRetries = Math.Max(1, maxRetries);
    }

    public async Task PublishAsync(string eventTypeName, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var db = _redis.Database;
        if (db == null)
        {
            await _redis.ConnectAsync().ConfigureAwait(false);
            db = _redis.Database ?? throw new InvalidOperationException("Redis 未连接，无法发布事件。");
        }

        try
        {
            var entries = new NameValueEntry[]
            {
                new(FieldType, eventTypeName),
                new(FieldPayload, payload.ToArray())
            };

            await db.StreamAddAsync(
                _streamKey,
                entries,
                maxLength: MaxStreamLength,
                useApproximateMaxLength: true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[RedisEventBus] 发布事件 {EventType} 到 Stream {StreamKey} 失败", eventTypeName, _streamKey);
            throw;
        }
    }

    public async Task StartConsumingAsync(
        Func<string, ReadOnlyMemory<byte>, CancellationToken, Task> onMessageReceived,
        CancellationToken cancellationToken = default)
    {
        var groupReady = false;
        var lastClaimAt = DateTime.MinValue;
        var claimCursor = "0-0";
        var errorBackoff = TimeSpan.FromSeconds(1);

        while (!cancellationToken.IsCancellationRequested)
        {
            var processedAny = false;
            var loopFailed = false;

            try
            {
                var db = await EnsureDatabaseAsync().ConfigureAwait(false);
                if (db == null)
                {
                    await DelayOrCancelAsync(errorBackoff, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (!groupReady)
                {
                    await EnsureConsumerGroupAsync(db).ConfigureAwait(false);
                    groupReady = true;
                }

                // 1. 启动即接管并定期用游标接管已超时未 ACK 的待处理消息；若游标未回到 0-0 则连续拉完本轮
                if (claimCursor != "0-0" || DateTime.UtcNow - lastClaimAt >= _claimIdleTime)
                {
                    var claimed = await db.StreamAutoClaimAsync(
                        _streamKey,
                        _groupName,
                        _consumerName,
                        minIdleTimeInMs: (long)_claimIdleTime.TotalMilliseconds,
                        startAtId: claimCursor,
                        count: 10).ConfigureAwait(false);

                    claimCursor = claimed.NextStartId.IsNullOrEmpty ? "0-0" : claimed.NextStartId.ToString();
                    if (claimCursor == "0-0")
                    {
                        lastClaimAt = DateTime.UtcNow;
                    }

                    if (claimed.ClaimedEntries is { Length: > 0 })
                    {
                        processedAny = true;
                        await ProcessBatchAsync(db, claimed.ClaimedEntries, onMessageReceived, cancellationToken).ConfigureAwait(false);
                    }
                }

                // 2. 从消费者组拉取新消息
                var entries = await db.StreamReadGroupAsync(
                    _streamKey,
                    _groupName,
                    _consumerName,
                    StreamPosition.NewMessages,
                    count: 10).ConfigureAwait(false);

                if (entries is { Length: > 0 })
                {
                    processedAny = true;
                    await ProcessBatchAsync(db, entries, onMessageReceived, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (RedisServerException ex) when (ex.Message.Contains("NOGROUP", StringComparison.OrdinalIgnoreCase))
            {
                groupReady = false;
                loopFailed = true;
            }
            catch (Exception ex)
            {
                loopFailed = true;
                _logger.LogError(ex, "[RedisEventBus] 消费 Stream {StreamKey} 异常，稍后重试", _streamKey);
            }

            if (loopFailed)
            {
                await DelayOrCancelAsync(errorBackoff, cancellationToken).ConfigureAwait(false);
            }
            else if (!processedAny)
            {
                await DelayOrCancelAsync(_pollDelay, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task ProcessBatchAsync(
        IDatabase db,
        StreamEntry[] entries,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, Task> onMessageReceived,
        CancellationToken cancellationToken)
    {
        foreach (var entry in entries)
        {
            try
            {
                await ProcessEntryAsync(db, entry, onMessageReceived, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "[RedisEventBus] 处理批次消息 {MessageId} 时发生传输层异常，跳过当前条目继续处理本批剩余消息",
                    entry.Id.ToString());
            }
        }
    }

    private async Task ProcessEntryAsync(
        IDatabase db,
        StreamEntry entry,
        Func<string, ReadOnlyMemory<byte>, CancellationToken, Task> onMessageReceived,
        CancellationToken cancellationToken)
    {
        var messageId = entry.Id.ToString();
        var eventType = entry[FieldType].ToString();
        byte[]? payload = entry[FieldPayload];

        if (string.IsNullOrWhiteSpace(eventType) || payload == null)
        {
            await db.StreamAcknowledgeAsync(_streamKey, _groupName, entry.Id).ConfigureAwait(false);
            return;
        }

        try
        {
            await onMessageReceived(eventType, payload, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 仅查询仍归属当前消费者的 PEL 记录（DeliveryCount 本即 Redis 维护的跨节点全局计数），
            // 避免慢节点在消息已被他节点 XAUTOCLAIM 接管后误写死信或误 XACK
            var pending = await db.StreamPendingMessagesAsync(
                _streamKey,
                _groupName,
                count: 1,
                consumerName: _consumerName,
                minId: entry.Id,
                maxId: entry.Id).ConfigureAwait(false);
            if (pending.Length == 0)
            {
                _logger.LogWarning(ex,
                    "[RedisEventBus] 消息 {MessageId} ({EventType}) 处理失败且已不在 PEL 中（可能已被其他节点接管并确认），跳过重复死信写入",
                    messageId, eventType);
                return;
            }

            var deliveryCount = pending[0].DeliveryCount;

            if (deliveryCount >= _maxRetries)
            {
                _logger.LogError(ex,
                    "[RedisEventBus] 消息 {MessageId} ({EventType}) 集群内已投递 {DeliveryCount} 次仍失败，转入死信队列 {DlqKey}",
                    messageId, eventType, deliveryCount, _dlqStreamKey);

                await db.StreamAddAsync(
                    _dlqStreamKey,
                    new NameValueEntry[]
                    {
                        new(FieldOriginalId, messageId),
                        new(FieldType, eventType),
                        new(FieldPayload, payload),
                        new(FieldError, ex.Message)
                    },
                    maxLength: MaxDeadLetterLength,
                    useApproximateMaxLength: true).ConfigureAwait(false);

                await db.StreamAcknowledgeAsync(_streamKey, _groupName, entry.Id).ConfigureAwait(false);
            }
            else
            {
                _logger.LogError(ex,
                    "[RedisEventBus] 处理消息 {MessageId} ({EventType}) 失败（第 {DeliveryCount}/{Max} 次），保留在待处理队列等待重投",
                    messageId, eventType, deliveryCount, _maxRetries);
            }

            return;
        }

        await db.StreamAcknowledgeAsync(_streamKey, _groupName, entry.Id).ConfigureAwait(false);
    }

    private async Task EnsureConsumerGroupAsync(IDatabase db)
    {
        try
        {
            await db.StreamCreateConsumerGroupAsync(
                _streamKey,
                _groupName,
                StreamPosition.Beginning,
                createStream: true).ConfigureAwait(false);
        }
        catch (RedisServerException ex) when (ex.Message.Contains("BUSYGROUP", StringComparison.OrdinalIgnoreCase))
        {
            // 消费者组已存在
        }
    }

    private async Task<IDatabase?> EnsureDatabaseAsync()
    {
        if (_redis.Database != null) return _redis.Database;

        try
        {
            await _redis.ConnectAsync().ConfigureAwait(false);
            return _redis.Database;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[RedisEventBus] 连接 Redis 失败");
            return null;
        }
    }

    private static async Task DelayOrCancelAsync(TimeSpan delay, CancellationToken ct)
    {
        try
        {
            await Task.Delay(delay, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

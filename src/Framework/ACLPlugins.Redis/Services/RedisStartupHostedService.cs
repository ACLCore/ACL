using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Redis.Services;

/// <summary>
/// 宿主启动时建立共享 Redis 连接并输出状态日志；未配置时明确记录降级为单机实现。
/// </summary>
internal sealed class RedisStartupHostedService(
    IRedisService redis,
    ILogger<RedisStartupHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var traceScope = ACLPlugins.Abstractions.Routing.AclTrace.StartOperation("ACL.RedisStartup");

        if (redis is NullRedisService)
        {
            logger.LogInformation("[Redis] 未配置有效连接，当前使用单机实现（内存缓存 + LocalDistributedLock）。");
            return;
        }

        try
        {
            await redis.ConnectAsync().ConfigureAwait(false);
            logger.LogInformation("[Redis] 共享连接已初始化 (InstancePrefix={Prefix}, Connected={Connected})。",
                redis.InstancePrefix, redis.Connection?.IsConnected ?? false);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[Redis] 启动期建连失败，客户端将在后台自动重试。");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

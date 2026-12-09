using System;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.StackExchangeRedis;
using Microsoft.Extensions.Options;

namespace ACLPlugins.Redis.Options;

internal sealed class RedisKeyManagementOptionsSetup(IRedisService redis) : IConfigureOptions<KeyManagementOptions>
{
    public void Configure(KeyManagementOptions options)
    {
        var key = $"{redis.InstancePrefix}DataProtection-Keys";
        // 正常由 RedisStartupHostedService 在宿主启动期异步建连；
        // 若 DataProtection 提前触发，兜底调用 ConnectAsync（已启用 AbortOnConnectFail=false，首次不可达等待 ConnectTimeout 后转入后台自动重连）。
        options.XmlRepository = new RedisXmlRepository(() =>
        {
            if (redis.Database == null)
            {
                redis.ConnectAsync().GetAwaiter().GetResult();
            }
            return redis.Database ?? throw new InvalidOperationException("Redis database is not connected.");
        }, key);
    }
}

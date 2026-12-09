using System;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Options;

namespace ACLPlugins.Redis.Options;

internal sealed class RedisCacheOptionsSetup(
    IRedisService redis,
    IOptions<RedisOptions> redisOptions) : IConfigureOptions<RedisCacheOptions>
{
    public void Configure(RedisCacheOptions options)
    {
        var value = redisOptions.Value;
        options.InstanceName = value.InstancePrefix;
        options.ConnectionMultiplexerFactory = async () =>
        {
            if (redis.Connection == null)
            {
                await redis.ConnectAsync().ConfigureAwait(false);
            }
            return redis.Connection ?? throw new InvalidOperationException("Redis connection is not available.");
        };
    }
}

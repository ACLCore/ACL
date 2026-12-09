using System;
using System.Linq;
using ACLPlugins.Abstractions;
using ACLPlugins.Abstractions.Events;
using ACLPlugins.Abstractions.Locking;
using ACLPlugins.Redis.Options;
using ACLPlugins.Redis.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ACLPlugins.Redis;

public static class AclRedisServiceCollectionExtensions
{
    public static IServiceCollection AddAclRedis(
        this IServiceCollection services,
        IConfiguration configuration,
        ILogger? logger = null)
    {
        services.TryAddSingleton<IDistributedLock, LocalDistributedLock>();
        services.AddHostedService<RedisStartupHostedService>();

        var configuredTransport = configuration["EventBus:Transport"];
        var wantsRedisBus = string.Equals(configuredTransport, "Redis", StringComparison.OrdinalIgnoreCase);

        var rawConfig = configuration["Redis:Configuration"];
        if (string.IsNullOrWhiteSpace(rawConfig))
        {
            if (wantsRedisBus)
            {
                throw new FatalStartupException(
                    "已配置 EventBus:Transport=Redis，但未配置 Redis:Configuration，拒绝静默退化为进程内事件总线。");
            }

            services.TryAddSingleton<IRedisService>(NullRedisService.Instance);
            return services;
        }

        var bound = RedisOptionsValidator.TryBindConfiguration(configuration, logger, out var redisOptions);
        var errors = bound
            ? RedisOptionsValidator.Validate(redisOptions).ToList()
            : [new System.ComponentModel.DataAnnotations.ValidationResult("Redis:Configuration 格式解析失败。")];

        if (errors.Count > 0)
        {
            var reason = string.Join(" ", errors.Select(e => e.ErrorMessage));
            throw new FatalStartupException($"已配置 Redis:Configuration 但内容无效，拒绝静默退化为单机模式：{reason}");
        }

        services.Configure<RedisOptions>(o =>
        {
            o.Configuration = redisOptions.Configuration;
            o.ConfigurationOptions = redisOptions.ConfigurationOptions;
            o.InstancePrefix = redisOptions.InstancePrefix;
        });

        services.AddSingleton<IRedisDatabaseFactory, RedisDatabaseFactory>();
        services.AddSingleton<IRedisService, RedisService>();

        // 配置了有效 Redis 后，默认启用分布式缓存、分布式锁与 DataProtection 密钥共享
        services.AddTransient<IConfigureOptions<RedisCacheOptions>, RedisCacheOptionsSetup>();
        services.Replace(ServiceDescriptor.Singleton<IDistributedCache>(sp =>
            new RedisCacheWrapper(new RedisCache(sp.GetRequiredService<IOptions<RedisCacheOptions>>()))));

        services.Replace(ServiceDescriptor.Singleton<IDistributedLock, RedisLock>());
        services.AddTransient<IConfigureOptions<KeyManagementOptions>, RedisKeyManagementOptionsSetup>();
        // 统一跨节点 ApplicationDiscriminator，避免各节点 ContentRootPath 不同导致 Antiforgery / DataProtection 解密失败
        services.PostConfigure<DataProtectionOptions>(o =>
        {
            o.ApplicationDiscriminator = string.IsNullOrEmpty(redisOptions.InstancePrefix)
                ? "ACLPlugins"
                : $"{redisOptions.InstancePrefix}ACLPlugins";
        });

        // 仅当显式配置 EventBus:Transport=Redis 时替换事件总线，不隐式覆盖未配置或 InProcess / RabbitMQ
        if (wantsRedisBus)
        {
            services.Replace(ServiceDescriptor.Singleton<IEventBusTransport, RedisEventBusTransport>());
        }

        return services;
    }
}

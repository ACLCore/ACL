using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace ACLPlugins.Redis;

internal static class RedisOptionsValidator
{
    public static bool TryBindConfiguration(
        IConfiguration configuration,
        ILogger? logger,
        out RedisOptions options)
    {
        options = new RedisOptions();
        var section = configuration.GetSection("Redis");
        var connStr = section["Configuration"];

        if (string.IsNullOrWhiteSpace(connStr))
        {
            return true;
        }

        try
        {
            var configOptions = ConfigurationOptions.Parse(connStr);
            // 强制关闭启动失败即中止，保证 Redis 短暂不可达或集群切主时客户端在后台自动重连
            configOptions.AbortOnConnectFail = false;

            options.Configuration = connStr;
            options.ConfigurationOptions = configOptions;
            options.InstancePrefix = section["InstancePrefix"] ?? string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            logger?.LogError(ex, "Redis:Configuration 解析失败。");
            return false;
        }
    }

    public static IEnumerable<ValidationResult> Validate(RedisOptions options)
    {
        if (options.ConfigurationOptions is null || options.ConfigurationOptions.EndPoints.Count == 0)
        {
            yield return new ValidationResult("Redis:Configuration 缺失或未包含有效节点。");
        }
    }
}

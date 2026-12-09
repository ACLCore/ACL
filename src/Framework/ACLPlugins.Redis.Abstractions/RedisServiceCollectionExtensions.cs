using System.Linq;
using ACLPlugins.Redis;

namespace Microsoft.Extensions.DependencyInjection;

public static class RedisServiceCollectionExtensions
{
    /// <summary>
    /// 判断当前容器是否已注册有效的 Redis 服务（非 <see cref="NullRedisService"/>）。
    /// </summary>
    public static bool IsRedisConfigured(this IServiceCollection services)
    {
        var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(IRedisService));
        return descriptor != null &&
               descriptor.ImplementationType != typeof(NullRedisService) &&
               descriptor.ImplementationInstance is not NullRedisService;
    }
}

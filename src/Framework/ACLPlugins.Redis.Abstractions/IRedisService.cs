using System.Threading.Tasks;
using StackExchange.Redis;

namespace ACLPlugins.Redis;

/// <summary>
/// 提供 Redis 连接与数据库访问契约。
/// 未配置 Redis:Configuration 时以 <see cref="NullRedisService"/> 注册，走单机默认实现；配置非空但无效时由 AddAclRedis 快速失败。
/// </summary>
public interface IRedisService
{
    Task ConnectAsync();
    IConnectionMultiplexer? Connection { get; }
    string InstancePrefix { get; }
    IDatabase? Database { get; }
}

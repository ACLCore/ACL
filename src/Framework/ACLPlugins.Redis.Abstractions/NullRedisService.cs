using System.Threading.Tasks;
using StackExchange.Redis;

namespace ACLPlugins.Redis;

public sealed class NullRedisService : IRedisService
{
    public static readonly NullRedisService Instance = new();

    private NullRedisService() { }

    public IConnectionMultiplexer? Connection => null;
    public string InstancePrefix => string.Empty;
    public IDatabase? Database => null;

    public Task ConnectAsync() => Task.CompletedTask;
}

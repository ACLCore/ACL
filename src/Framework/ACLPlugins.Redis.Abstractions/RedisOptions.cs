using StackExchange.Redis;

namespace ACLPlugins.Redis;

public sealed class RedisOptions
{
    public string? Configuration { get; set; }
    public ConfigurationOptions? ConfigurationOptions { get; set; }
    public string InstancePrefix { get; set; } = string.Empty;
}

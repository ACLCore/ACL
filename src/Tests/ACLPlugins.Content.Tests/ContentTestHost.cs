using ACLPlugins.TestSupport;
using ACLPlugins.Core.Content;
using ACLPlugins.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace ACLPlugins.Content.Tests;

/// <summary>一块独立的库，只装内容内核，不带 Host 和业务插件。</summary>
public sealed class ContentTestHost : IDisposable
{
    private readonly string? _sqlitePath;

    public ContentTestHost() : this((Action<IServiceCollection>?)null) { }

    /// <summary>configure 在 AddContentManagement 之后、建容器之前调用（例如替换某个服务注册）。</summary>
    public ContentTestHost(Action<IServiceCollection>? configure)
    {
        _sqlitePath = Path.Combine(Path.GetTempPath(), $"content_{Guid.NewGuid():N}.db");
        _configure = configure;
        Init(AclTestDb.Conn($"Data Source={_sqlitePath}"), AclTestDb.Kind);
    }

    private readonly Action<IServiceCollection>? _configure;

    public ContentTestHost(string connectionString, DbType dbType) => Init(connectionString, dbType);

    /// <summary>服务器库 + 额外登记（例如 IConfiguration）。</summary>
    public ContentTestHost(string connectionString, DbType dbType, Action<IServiceCollection> configure)
    {
        _configure = configure;
        Init(connectionString, dbType);
    }

    private void Init(string connectionString, DbType dbType)
    {
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));
        services.AddGlobalSqlSugarClient(connectionString, dbType);
        services.AddContentManagement();
        _configure?.Invoke(services);
        // 默认是普通登录用户（T1/E1）；没有用户不再等于系统会话
        services.AddTestSession();
        Provider = services.BuildServiceProvider();

        // 建表是系统级动作
        using var system = TestSession.System("建表是系统级动作");
        using var scope = Provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        ContentSchema.Ensure(db);
    }

    public ServiceProvider Provider { get; private set; } = null!;

    public IServiceScope CreateScope() => Provider.CreateScope();

    public void Dispose()
    {
        Provider.Dispose();
        if (_sqlitePath == null)
            return;

        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _sqlitePath, _sqlitePath + "-wal", _sqlitePath + "-shm" })
        {
            try { AclTestDb.Release(file); } catch { }
                try { File.Delete(file); } catch (IOException) { }
        }
    }

}

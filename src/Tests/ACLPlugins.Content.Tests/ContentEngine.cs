using SqlSugar;

namespace ACLPlugins.Content.Tests;

/// <summary>
/// 内容查询要在真正的库上跑。SQLite 用临时文件。
/// 其余四个库（SQL Server、PostgreSQL、MySQL、Oracle）和其他测试一样走 <see cref="AclTestDb"/>：
/// 连 scripts/test-db.sh 起的容器（ACL_TEST_CONN_&lt;DB&gt; 可覆盖），每个测试单独建库（Oracle 为独立用户），结束删掉。
/// </summary>
public sealed class ContentEngine : IDisposable
{
    public const string Sqlite = "Sqlite";
    public const string SqlServer = "SqlServer";
    public const string PostgreSQL = "PostgreSQL";
    public const string MySql = "MySql";
    public const string Oracle = "Oracle";

    public static readonly string[] Names = { Sqlite, SqlServer, PostgreSQL, MySql, Oracle };

    private readonly Action? _drop;

    private ContentEngine(string name, ContentTestHost host, Action? drop)
    {
        Name = name;
        Host = host;
        _drop = drop;
    }

    public string Name { get; }

    public ContentTestHost Host { get; }

    public static bool RequireEngines =>
        string.Equals(Environment.GetEnvironmentVariable("CONTENT_REQUIRE_ENGINES"), "1", StringComparison.Ordinal);

    /// <summary>SQLite 总是跑；其他库和 MultiDbTestBase 一样，只在 ACL_TEST_DB 列出时跑（不按“端口恰好能连上”决定）。</summary>
    public static bool IsEnabled(string name)
    {
        var kind = Parse(name);
        return kind == DbType.Sqlite || AclTestDb.IsEnabled(kind);
    }


    public static ContentEngine Open(string name)
    {
        var kind = Parse(name);
        if (kind == DbType.Sqlite)
        {
            // 显式用 SQLite 文件：无参 ContentTestHost 跟随 ACL_TEST_DB，会在 ACL_TEST_DB=oracle 时把 "Sqlite" 这一行也跑到 Oracle 上
            var path = Path.Combine(Path.GetTempPath(), $"content_{Guid.NewGuid():N}.db");
            return new ContentEngine(Sqlite, new ContentTestHost($"Data Source={path}", DbType.Sqlite), () =>
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { File.Delete(path); } catch { }
            });
        }

        var database = AclTestDb.CreateDatabase(kind);
        try
        {
            var host = new ContentTestHost(AclTestDb.ConnFor(kind, database), kind);
            return new ContentEngine(name, host, () => AclTestDb.DropDatabase(kind, database));
        }
        catch
        {
            AclTestDb.DropDatabase(kind, database);
            throw;
        }
    }

    public void Dispose()
    {
        Host.Dispose();
        _drop?.Invoke();
    }

    public static DbType Parse(string name) => name switch
    {
        Sqlite => DbType.Sqlite,
        SqlServer => DbType.SqlServer,
        PostgreSQL => DbType.PostgreSQL,
        MySql => DbType.MySql,
        Oracle => DbType.Oracle,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "未知的数据库")
    };
}

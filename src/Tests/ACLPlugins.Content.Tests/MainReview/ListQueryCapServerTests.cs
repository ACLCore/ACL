using System.Diagnostics;
using ACL.SharedEntities;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using ACLPlugins.TestSupport;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Content.Tests.MainReview;

public abstract class ListQueryCapServerTests : MultiDbTestBase, IDisposable
{
    private const string TimeoutKey = "ApiSetting:ContentListQueryTimeoutSeconds";
    private const int Rows = 100_000;
    private const int BulkPage = 20_000;
    private ContentTestHost? _host;

    protected ListQueryCapServerTests(DbType kind) : base(kind) { }

    public new void Dispose() { _host?.Dispose(); base.Dispose(); }

    private ContentTestHost Host(string? timeout, CancellationToken? requestAborted = null)
    {
        var data = new Dictionary<string, string?>();
        if (timeout != null) data[TimeoutKey] = timeout;
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(data).Build();
        return _host = new ContentTestHost(ConnectionString, DbKind, s =>
        {
            s.AddSingleton<IConfiguration>(cfg);
            if (requestAborted is { } token)
                s.AddSingleton<Microsoft.AspNetCore.Http.IHttpContextAccessor>(new Microsoft.AspNetCore.Http.HttpContextAccessor
                {
                    HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = token }
                });
        });
    }

    /// <summary>产品默认语句超时（秒）：反射 ListQueryTimeout.Seconds(null)，没有该类型时 5。</summary>
    private static int DefaultTimeoutSeconds()
    {
        var t = typeof(ACLPlugins.Core.Content.ContentSchema).Assembly.GetType("ACLPlugins.Core.Content.ListQueryTimeout");
        var m = t?.GetMethod("Seconds", new[] { typeof(IConfiguration) });
        return m?.Invoke(null, new object?[] { null }) is int s ? s : 5;
    }

    private static async Task<string[]> DefineAsync(IServiceProvider sp, string type, int fields)
    {
        var names = Enumerable.Range(1, fields).Select(i => "F" + i).ToArray();
        var defs = sp.GetRequiredService<IContentDefinitionManager>();
        await defs.AlterPartDefinitionAsync(type, part =>
        {
            foreach (var n in names) part.WithField<TextField>(n, f => f.WithDisplayName(n).Filterable());
        });
        await defs.AlterTypeDefinitionAsync(type, t => t.DisplayedAs(type).Creatable().Listable().WithPart(type));
        return names;
    }

    /// <summary>10 万行、MaxFilterColumns 个可筛选文本列，全部取值 "hit"（每列筛选都不收窄，最坏情况）；BulkCopy 写内容行，索引按产品规则重建。</summary>
    private static async Task SeedWideAsync(IServiceProvider sp, string type, string[] names)
    {
        var db = sp.GetRequiredService<ISqlSugarClient>();
        db.Ado.CommandTimeOut = 1200;
        if (db.CurrentConnectionConfig.DbType == DbType.MySql) db.Ado.ExecuteCommand("SET GLOBAL local_infile = 1");
        var json = "{" + string.Join(",", names.Select(n => $"\"{n}\":\"hit\"")) + "}";
        var stamp = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var offset = 0; offset < Rows; offset += BulkPage)
        {
            var items = new List<ContentItemRecord>(BulkPage);
            for (var i = offset; i < offset + BulkPage; i++)
                items.Add(new ContentItemRecord
                {
                    Id = 1_000_000L + i, ETag = "1", CreatedAt = stamp, CreatedBy = "", UpdatedAt = stamp, UpdatedBy = "", IsDeleted = false,
                    ContentType = type, Code = $"CAP{i:D7}", Name = "cap", OrgId = "*", EnterpriseId = "*", DataJson = json
                });
            await db.Fastest<ContentItemRecord>().PageSize(BulkPage).BulkCopyAsync(items);
        }
        await sp.GetRequiredService<IContentIndexRebuilder>().RebuildAsync(type, BulkPage);
    }

    /// <summary>恰好 MaxFilterColumns 列（不硬编码 32）在 10 万行上于语句超时内完成（不抛 QUERY_TIMEOUT，耗时 &lt; 超时）。</summary>
    [SkippableFact]
    public async Task Max_Filter_Columns_On_100k_Rows_Complete_Within_Statement_Timeout()
    {
        var host = Host(timeout: null);
        using var scope = host.CreateScope();
        const string type = "CapLab";
        var names = await DefineAsync(scope.ServiceProvider, type, ContentListQuery.MaxFilterColumns);
        await SeedWideAsync(scope.ServiceProvider, type, names);
        var content = scope.ServiceProvider.GetRequiredService<IContentManager>();
        var query = new ContentListQuery
        {
            Take = 25,
            Filters = names.Select(n => new ContentColumnFilter { Field = n, Values = new[] { "hit" } }).ToArray()
        };
        var limit = TimeSpan.FromSeconds(DefaultTimeoutSeconds());
        var sw = Stopwatch.StartNew();
        Exception? error = null;
        try { await content.ListPageAsync(type, query); } catch (Exception ex) { error = ex; }
        sw.Stop();
        Assert.True(error == null && sw.Elapsed < limit,
            $"{DbKind}: {ContentListQuery.MaxFilterColumns} 列 / {Rows} 行 用时 {sw.Elapsed.TotalSeconds:F2}s（超时 {limit.TotalSeconds}s），异常：{error?.GetType().Name}");
    }

    /// <summary>
    /// 超时后服务器上那条语句不再运行（取消真的送到了服务器，不是只放弃等待）。
    /// 故障注入：分页查询包一层带唯一注释标记的慢条件（各库原生 sleep/重计算），后台发起请求；
    /// 等到 超时 + 3 秒 后，用管理员连接查会话/进程表（标记经参数传入，避免匹配到自己），有界重试至多 10 秒，标记须消失。
    /// HEAD 上无超时：那时语句仍在跑 → 红。
    /// </summary>
    [SkippableFact]
    public async Task Timed_Out_Statement_Is_No_Longer_Running_On_Server()
    {
        var running = await RunSlowAndCountAsync(timeout: "1", abortAfter: null, waitBeforeCheck: TimeSpan.FromSeconds(1 + 3));
        Assert.True(running.Count == 0, $"{DbKind}: 超时后服务器上仍有 {running.Count} 条带标记 {running.Marker} 的语句在运行");
    }

    /// <summary>
    /// 客户端断开（直接调用服务，令牌传给 ListPageAsync；HEAD 无该重载时 Assert 失败而非静默）：令牌在慢查询中途取消后，服务器上那条语句不再运行。
    /// 语句超时配 60 秒，排除超时的作用；取消在 1 秒后触发，3 秒后开始查会话表（有界重试 10 秒）。
    /// </summary>
    [SkippableFact]
    public async Task Client_Aborted_Statement_Is_No_Longer_Running_On_Server()
    {
        var running = await RunSlowAndCountAsync(timeout: "60", abortAfter: TimeSpan.FromSeconds(1), waitBeforeCheck: TimeSpan.FromSeconds(1 + 3));
        Assert.True(running.Count == 0, $"{DbKind}: 客户端取消后服务器上仍有 {running.Count} 条带标记 {running.Marker} 的语句在运行");
    }

    private async Task<(int Count, string Marker)> RunSlowAndCountAsync(string timeout, TimeSpan? abortAfter, TimeSpan waitBeforeCheck)
    {
        var aborted = new CancellationTokenSource();
        var host = Host(timeout);
        using var scope = host.CreateScope();
        const string type = "CapSlow";
        await DefineAsync(scope.ServiceProvider, type, 1);
        var content = scope.ServiceProvider.GetRequiredService<IContentManager>();
        foreach (var code in new[] { "S1", "S2" })
        {
            var item = await content.NewAsync(type);
            item.Code = code; item.Name = code;
            await content.CreateAsync(item);
        }

        var marker = "PRBOT-SLOW-" + Guid.NewGuid().ToString("N")[..12];
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var injected = 0;
        db.Aop.OnExecutingChangeSql = (sql, pars) =>
        {
            var page = sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) && sql.Contains("DataJson", StringComparison.OrdinalIgnoreCase)
                       && Interlocked.Exchange(ref injected, 1) == 0;
            return new KeyValuePair<string, SugarParameter[]>(page ? Slow(sql, marker) : sql, pars);
        };

        var call = Task.Run(async () =>
        {
            try
            {
                if (abortAfter == null) await content.ListPageAsync(type, new ContentListQuery { Take = 10 });
                else await ListPageWithTokenAsync(content, type, new ContentListQuery { Take = 10 }, aborted.Token);
            }
            catch (Exception ex) when (ex is not Xunit.Sdk.XunitException) { }
        });
        if (abortAfter is { } after) aborted.CancelAfter(after);
        await Task.WhenAny(call, Task.Delay(waitBeforeCheck));
        if (call.IsFaulted) await call; // 重载不存在等断言失败直接冒出

        var watcher = Watcher();
        var deadline = DateTime.UtcNow.AddSeconds(10);
        int running;
        while ((running = Running(watcher, marker)) > 0 && DateTime.UtcNow < deadline)
            await Task.Delay(500);
        return (running, marker);
    }

    /// <summary>
    /// 查会话表的连接。Oracle：不用 sysdba/管理员查——夹具用管理员把 V_$SESSION、V_$SQL 的 SELECT 授给测试用户，再以测试用户查。
    /// 其他库：管理员连接（MySQL PROCESSLIST 无 PROCESS 权限只见本用户线程等，非本裁定范围）。
    /// </summary>
    private SqlSugarClient Watcher()
    {
        if (DbKind != DbType.Oracle)
            return new SqlSugarClient(new ConnectionConfig { ConnectionString = AclTestDb.AdminFor(DbKind), DbType = DbKind, IsAutoCloseConnection = true });
        var user = System.Text.RegularExpressions.Regex.Match(ConnectionString, @"User Id=([^;]*)", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Groups[1].Value;
        using (var sys = new SqlSugarClient(new ConnectionConfig { ConnectionString = OracleSysDba(), DbType = DbKind, IsAutoCloseConnection = true }))
        {
            sys.Ado.ExecuteCommand($"GRANT SELECT ON SYS.V_$SESSION TO {user}");
            sys.Ado.ExecuteCommand($"GRANT SELECT ON SYS.V_$SQL TO {user}");
        }
        return new SqlSugarClient(new ConnectionConfig { ConnectionString = ConnectionString, DbType = DbKind, IsAutoCloseConnection = true });
    }

    /// <summary>
    /// Oracle SYS（AS SYSDBA）连接，只用来一次性授权。环境变量 ACL_TEST_CONN_ORACLE_SYS 优先（完整连接串，须含 DBA Privilege=SYSDBA）；
    /// 否则沿用管理员连接串（ACL_TEST_CONN_ORACLE / ACL_TEST_CONN / scripts/test-db.sh 容器）的 Data Source 与密码，
    /// 换成 User Id=sys;DBA Privilege=SYSDBA（gvenzl/oracle-free 容器 SYS 与 SYSTEM 同密码 ORACLE_PASSWORD）。
    /// </summary>
    private static string OracleSysDba()
    {
        var env = Environment.GetEnvironmentVariable("ACL_TEST_CONN_ORACLE_SYS");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        var admin = AclTestDb.AdminFor(DbType.Oracle);
        var cs = System.Text.RegularExpressions.Regex.Replace(admin, @"User Id=[^;]*", "User Id=sys", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return cs.TrimEnd(';') + ";DBA Privilege=SYSDBA";
    }

    private string Slow(string sql, string marker) => DbKind switch
    {
        DbType.MySql => $"/*{marker}*/ SELECT * FROM ({sql}) prbot_t WHERE (SELECT SLEEP(60)) = 0",
        DbType.PostgreSQL => $"/*{marker}*/ SELECT * FROM ({sql}) prbot_t WHERE (SELECT 1 FROM pg_sleep(60)) = 1",
        DbType.SqlServer => $"/*{marker}*/ SELECT * FROM ({sql}) prbot_t WHERE (SELECT COUNT_BIG(*) FROM sys.all_objects a CROSS JOIN sys.all_objects b CROSS JOIN sys.all_objects c) >= 0",
        DbType.Oracle => $"SELECT /*{marker}*/ * FROM ({sql}) prbot_t WHERE (SELECT COUNT(*) FROM all_objects a CROSS JOIN all_objects b CROSS JOIN all_objects c) >= 0",
        _ => sql
    };

    private int Running(SqlSugarClient admin, string marker) // Oracle 时 admin 实为已授权的测试用户连接
    {
        var p = new SugarParameter("@m", marker);
        return DbKind switch
        {
            DbType.SqlServer => admin.Ado.GetInt("SELECT COUNT(*) FROM sys.dm_exec_requests r CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t WHERE r.session_id <> @@SPID AND t.text LIKE '%' + @m + '%'", p),
            DbType.MySql => admin.Ado.GetInt("SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE ID <> CONNECTION_ID() AND COMMAND <> 'Sleep' AND INFO LIKE CONCAT('%', @m, '%')", p),
            DbType.PostgreSQL => admin.Ado.GetInt("SELECT COUNT(*) FROM pg_stat_activity WHERE pid <> pg_backend_pid() AND state = 'active' AND query LIKE '%' || @m || '%'", p),
            DbType.Oracle => admin.Ado.GetInt("SELECT COUNT(*) FROM sys.v_$session s JOIN sys.v_$sql q ON s.sql_id = q.sql_id WHERE s.status = 'ACTIVE' AND s.audsid <> USERENV('SESSIONID') AND q.sql_text LIKE '%' || :m || '%'", new SugarParameter(":m", marker)),
            _ => 0
        };
    }

    /// <summary>Grok 设计：IContentManager.ListPageAsync(string, ContentListQuery, CancellationToken)。反射找重载，HEAD 上没有则明确失败。</summary>
    internal static Task<ContentItemPage> ListPageWithTokenAsync(IContentManager content, string type, ContentListQuery query, CancellationToken token)
    {
        var m = typeof(IContentManager).GetMethod("ListPageAsync", new[] { typeof(string), typeof(ContentListQuery), typeof(CancellationToken) });
        Assert.True(m != null, "IContentManager.ListPageAsync(string, ContentListQuery, CancellationToken) 重载不存在：取消令牌无法传给列表查询");
        return (Task<ContentItemPage>)m!.Invoke(content, new object[] { type, query, token })!;
    }
}

public class ListQueryCapServerTests_SqlServer() : ListQueryCapServerTests(DbType.SqlServer);
public class ListQueryCapServerTests_MySql() : ListQueryCapServerTests(DbType.MySql);
public class ListQueryCapServerTests_Postgres() : ListQueryCapServerTests(DbType.PostgreSQL);
public class ListQueryCapServerTests_Oracle() : ListQueryCapServerTests(DbType.Oracle);

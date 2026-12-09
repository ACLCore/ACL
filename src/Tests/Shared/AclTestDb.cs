// 测试库切换：环境变量 ACL_TEST_DB=sqlite|sqlserver|mysql|postgres|oracle（默认 sqlite，行为与原来一致）。
// 服务器连接串用 ACL_TEST_CONN 覆盖（管理员账号，不含库名），默认对应 scripts/test-db.sh 起的容器。
// 每个原 SQLite 文件（同一 Data Source）映射到一个独立的库（Oracle 为独立用户/schema），
// 进程结束时删除本进程建的库；启动时顺手清掉已不存在进程留下的 acl_t_* 库。
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using SqlSugar;

internal static class AclTestDb
{
    public static readonly string Name = ((Environment.GetEnvironmentVariable("ACL_TEST_DB") ?? "sqlite").Split(',')[0]).Trim().ToLowerInvariant();
    public static bool IsSqlite => Name is "" or "sqlite";

    public static DbType Kind => Name switch
    {
        "" or "sqlite" => DbType.Sqlite,
        "sqlserver" or "mssql" => DbType.SqlServer,
        "mysql" => DbType.MySql,
        "postgres" or "postgresql" or "pg" => DbType.PostgreSQL,
        "oracle" => DbType.Oracle,
        _ => throw new NotSupportedException("ACL_TEST_DB=" + Name)
    };
    public static string KindName => Kind.ToString();

    public static string EnvName(DbType kind) => kind switch
    {
        DbType.Sqlite => "sqlite", DbType.SqlServer => "sqlserver", DbType.MySql => "mysql",
        DbType.PostgreSQL => "postgres", DbType.Oracle => "oracle", _ => kind.ToString().ToLowerInvariant()
    };

    /// <summary>ACL_TEST_DB 可写逗号分隔的多个库，MultiDbTestBase 的各子类按此决定跑还是跳过。</summary>
    public static bool IsEnabled(DbType kind) =>
        (Environment.GetEnvironmentVariable("ACL_TEST_DB") ?? "sqlite").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.ToLowerInvariant() switch { "" => "sqlite", "mssql" => "sqlserver", "postgresql" or "pg" => "postgres", var x => x })
            .Contains(EnvName(kind));

    const string Pwd = "Test123!Strong";
    static string Admin => AdminFor(Kind);

    /// <summary>某种库的管理员连接串：ACL_TEST_CONN_&lt;DB&gt; 优先，其次 ACL_TEST_CONN（仅对当前 ACL_TEST_DB 生效），否则用 scripts/test-db.sh 起的容器。</summary>
    public static string AdminFor(DbType kind) => Environment.GetEnvironmentVariable("ACL_TEST_CONN_" + EnvName(kind).ToUpperInvariant())
        ?? (kind == Kind ? Environment.GetEnvironmentVariable("ACL_TEST_CONN") : null) ?? kind switch
    {
        DbType.SqlServer => $"Server=localhost,14333;User Id=sa;Password={Pwd};TrustServerCertificate=True;Encrypt=False;Max Pool Size=400",
        DbType.MySql => $"Server=localhost;Port=13306;User Id=root;Password={Pwd};CharSet=utf8mb4;AllowUserVariables=True;AllowLoadLocalInfile=True;Max Pool Size=400",
        DbType.PostgreSQL => $"Host=localhost;Port=15432;Username=postgres;Password={Pwd};Maximum Pool Size=200",
        DbType.Oracle => $"Data Source=localhost:11521/FREEPDB1;User Id=system;Password={Pwd};Min Pool Size=0;Incr Pool Size=1;Max Pool Size=200",
        _ => ""
    };

    static readonly ConcurrentDictionary<string, string> Map = new();
    static readonly ConcurrentDictionary<string, byte> Created = new();
    static int _seq;
    // 基准用：ACL_BENCH_KEEP_DB=1 时库名不用 acl_t_ 前缀（别的进程的 SweepOrphans 不会删），退出时也不删；
    // ACL_BENCH_REUSE_DB=<库名> 时直接连已有库，不建不删。
    public static readonly bool KeepDb = Environment.GetEnvironmentVariable("ACL_BENCH_KEEP_DB") == "1";
    // 只在基准进程里生效：测试进程（testhost）里即使环境变量残留也不复用，免得测试连到 bench 的库上读写、又不清理。
    public static readonly string? ReuseDb = ResolveReuseDb();

    static string? ResolveReuseDb()
    {
        var name = Environment.GetEnvironmentVariable("ACL_BENCH_REUSE_DB");
        if (string.IsNullOrEmpty(name)) return null;
        var entry = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name;
        if (entry == "ACLPlugins.Content.Benchmarks") return name;
        Console.Error.WriteLine($"ACL_BENCH_REUSE_DB={name} 只在基准进程生效，当前进程 {entry ?? "?"} 忽略它。");
        return null;
    }
    static readonly string Prefix = KeepDb ? $"aclkeep_{Environment.ProcessId}_" : $"acl_t_{Environment.ProcessId}_";
    /// <summary>最近一次新建或复用的库名（KEEP/REUSE 时打印出来）。</summary>
    public static string? LastDb { get; private set; }

    static AclTestDb()
    {
        if (IsSqlite) return;
        SweepOrphans();
        if (!KeepDb && ReuseDb == null) AppDomain.CurrentDomain.ProcessExit += (_, _) => DropAll();
    }

    /// <summary>传入原 SQLite 连接串；SQLite 下原样返回，其他库返回同一文件对应的独立库连接串。</summary>
    public static string Conn(string sqliteConn)
    {
        if (IsSqlite) return sqliteConn;
        var m = Regex.Match(sqliteConn, @"Data\s*Source\s*=\s*([^;]*)", RegexOptions.IgnoreCase);
        var key = m.Success ? m.Groups[1].Value.Trim() : sqliteConn;
        var db = ReuseDb ?? (key == ":memory:" ? NewDb() : Map.GetOrAdd(key, _ => NewDb()));
        LastDb = db;
        return ConnFor(Kind, db);
    }

    /// <summary>测试结束时删掉该 SQLite 路径对应的库（在原来删 .sqlite 文件的地方调用），库不会随测试数累积。</summary>
    public static void Release(string sqlitePathOrConn)
    {
        if (IsSqlite || KeepDb || ReuseDb != null || string.IsNullOrEmpty(sqlitePathOrConn)) return;
        var m = Regex.Match(sqlitePathOrConn, @"Data\s*Source\s*=\s*([^;]*)", RegexOptions.IgnoreCase);
        var key = m.Success ? m.Groups[1].Value.Trim() : sqlitePathOrConn.Trim();
        if (!Map.TryRemove(key, out var db)) return;
        Created.TryRemove(db, out _);
        try { ClearPools(); using var c = AdminClient(); Drop(c, db); } catch { }
    }

    public static string ConnFor(DbType kind, string db) => kind switch
    {
        DbType.SqlServer => AdminFor(kind) + ";Database=" + db,
        DbType.MySql => AdminFor(kind) + ";Database=" + db,
        DbType.PostgreSQL => AdminFor(kind) + ";Database=" + db,
        DbType.Oracle => Regex.Replace(Regex.Replace(AdminFor(kind), @"User Id=[^;]*", "User Id=" + db, RegexOptions.IgnoreCase),
                                       @"Password=[^;]*", "Password=" + Pwd, RegexOptions.IgnoreCase),
        _ => throw new NotSupportedException()
    };

    static SqlSugarClient AdminClient() => AdminClient(Kind);
    static SqlSugarClient AdminClient(DbType kind) => new(new ConnectionConfig
    {
        DbType = kind,
        ConnectionString = kind switch
        {
            DbType.SqlServer => AdminFor(kind) + ";Database=master",
            DbType.PostgreSQL => AdminFor(kind) + ";Database=postgres",
            _ => AdminFor(kind)
        },
        IsAutoCloseConnection = true
    });

    static string NewDb()
    {
        var db = CreateDatabase(Kind);
        Created.TryAdd(db, 0);
        return db;
    }

    /// <summary>在指定库上新建一个空的测试库（Oracle 为用户），返回库名。调用方负责 DropDatabase。</summary>
    public static string CreateDatabase(DbType kind)
    {
        var db = Prefix + System.Threading.Interlocked.Increment(ref _seq) + "_" + Guid.NewGuid().ToString("N")[..8];
        using var c = AdminClient(kind);
        foreach (var sql in CreateSql(kind, db)) c.Ado.ExecuteCommand(sql);
        return db;
    }

    public static void DropDatabase(DbType kind, string db)
    {
        try { using var c = AdminClient(kind); c.Ado.ExecuteCommand(DropSql(kind, db)); } catch { }
    }

    static string[] CreateSql(DbType kind, string db) => kind switch
    {
        DbType.SqlServer => new[] { $"CREATE DATABASE [{db}]", $"ALTER DATABASE [{db}] SET RECOVERY SIMPLE" },
        DbType.MySql => new[] { $"CREATE DATABASE `{db}` CHARACTER SET utf8mb4 COLLATE utf8mb4_bin" },
        DbType.PostgreSQL => new[] { $"CREATE DATABASE \"{db}\" ENCODING 'UTF8' LC_COLLATE 'C' LC_CTYPE 'C' TEMPLATE template0" },
        DbType.Oracle => new[]
        {
            $"CREATE USER {db} IDENTIFIED BY \"{Pwd}\" QUOTA UNLIMITED ON USERS",
            $"GRANT CREATE SESSION, CREATE TABLE, CREATE SEQUENCE, CREATE VIEW, CREATE TRIGGER, CREATE PROCEDURE TO {db}"
        },
        _ => Array.Empty<string>()
    };

    static string DropSql(DbType kind, string db) => kind switch
    {
        DbType.SqlServer => $"IF DB_ID('{db}') IS NOT NULL BEGIN ALTER DATABASE [{db}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{db}] END",
        DbType.MySql => $"DROP DATABASE IF EXISTS `{db}`",
        DbType.PostgreSQL => $"DROP DATABASE IF EXISTS \"{db}\" WITH (FORCE)",
        DbType.Oracle => $"BEGIN FOR s IN (SELECT sid, serial# sr FROM v$session WHERE username = UPPER('{db}')) LOOP EXECUTE IMMEDIATE 'ALTER SYSTEM KILL SESSION ''' || s.sid || ',' || s.sr || ''' IMMEDIATE'; END LOOP; EXECUTE IMMEDIATE 'DROP USER {db} CASCADE'; END;",
        _ => ""
    };

    static string ListSql => Kind switch
    {
        DbType.SqlServer => "SELECT name FROM sys.databases WHERE name LIKE 'acl[_]t[_]%'",
        DbType.MySql => "SELECT schema_name FROM information_schema.schemata WHERE schema_name LIKE 'acl\\_t\\_%'",
        DbType.PostgreSQL => "SELECT datname FROM pg_database WHERE datname LIKE 'acl\\_t\\_%'",
        DbType.Oracle => "SELECT LOWER(username) FROM all_users WHERE username LIKE 'ACL\\_T\\_%' ESCAPE '\\'",
        _ => ""
    };

    static void ClearPools()
    {
        try
        {
            switch (Kind)
            {
                case DbType.SqlServer: Microsoft.Data.SqlClient.SqlConnection.ClearAllPools(); break;
                case DbType.MySql: MySqlConnector.MySqlConnection.ClearAllPools(); break;
                case DbType.PostgreSQL: Npgsql.NpgsqlConnection.ClearAllPools(); break;
                case DbType.Oracle: Oracle.ManagedDataAccess.Client.OracleConnection.ClearAllPools(); break;
            }
        }
        catch { }
    }

    static void Drop(SqlSugarClient c, string db)
    {
        try { c.Ado.ExecuteCommand(DropSql(Kind, db)); } catch { }
    }

    /// <summary>删掉已退出进程留下的库，避免崩溃/中断后库越积越多。</summary>
    static void SweepOrphans()
    {
        try
        {
            ClearPools();
            using var c = AdminClient();
            foreach (var db in c.Ado.SqlQuery<string>(ListSql))
            {
                var m = Regex.Match(db, @"^acl_t_(\d+)_");
                if (!m.Success || !int.TryParse(m.Groups[1].Value, out var pid)) continue;
                if (pid == Environment.ProcessId) continue;
                bool alive;
                try { alive = !Process.GetProcessById(pid).HasExited; } catch { alive = false; }
                if (!alive) Drop(c, db);
            }
        }
        catch { }
    }

    static void DropAll()
    {
        ClearPools();
        try
        {
            using var c = AdminClient();
            foreach (var db in Created.Keys) Drop(c, db);
        }
        catch { }
    }

    /// <summary>在指定表上安装拦截 INSERT 并抛出指定消息的触发器（跨五库统一的故障注入原语）。</summary>
    public static void BlockInsert(ISqlSugarClient db, string table, string triggerName, string message)
    {
        var dialect = ACLPlugins.Data.Dialects.SqlDialectFactory.Of(db);
        var quotedTable = dialect.Identifier(table);
        var escaped = message.Replace("'", "''");
        switch (dialect.DbType)
        {
            case DbType.Sqlite:
                db.Ado.ExecuteCommand($"CREATE TRIGGER {dialect.Quote(triggerName)} BEFORE INSERT ON {quotedTable} BEGIN SELECT RAISE(ABORT, '{escaped}'); END;");
                break;
            case DbType.SqlServer:
                db.Ado.ExecuteCommand($"CREATE TRIGGER {dialect.Quote(triggerName)} ON {quotedTable} INSTEAD OF INSERT AS BEGIN THROW 50001, N'{escaped}', 1; END;");
                break;
            case DbType.MySql or DbType.MySqlConnector:
                db.Ado.ExecuteCommand($"CREATE TRIGGER {dialect.Quote(triggerName)} BEFORE INSERT ON {quotedTable} FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = '{escaped}';");
                break;
            case DbType.PostgreSQL:
                var fn = dialect.Identifier(triggerName + "_fn");
                db.Ado.ExecuteCommand($"CREATE OR REPLACE FUNCTION {fn}() RETURNS trigger AS $$ BEGIN RAISE EXCEPTION '%', '{escaped}'; END; $$ LANGUAGE plpgsql;");
                db.Ado.ExecuteCommand($"CREATE TRIGGER {dialect.Identifier(triggerName)} BEFORE INSERT ON {quotedTable} FOR EACH ROW EXECUTE FUNCTION {fn}();");
                break;
            case DbType.Oracle:
                db.Ado.ExecuteCommand($"CREATE OR REPLACE TRIGGER {dialect.Identifier(triggerName)} BEFORE INSERT ON {quotedTable} BEGIN RAISE_APPLICATION_ERROR(-20001, '{escaped}'); END;");
                break;
        }
    }

    /// <summary>移除 <see cref="BlockInsert"/> 安装的触发器。</summary>
    public static void UnblockInsert(ISqlSugarClient db, string table, string triggerName)
    {
        var dialect = ACLPlugins.Data.Dialects.SqlDialectFactory.Of(db);
        if (dialect.DbType == DbType.PostgreSQL)
        {
            db.Ado.ExecuteCommand($"DROP TRIGGER {dialect.Identifier(triggerName)} ON {dialect.Identifier(table)};");
            db.Ado.ExecuteCommand($"DROP FUNCTION {dialect.Identifier(triggerName + "_fn")}();");
            return;
        }
        db.Ado.ExecuteCommand($"DROP TRIGGER {dialect.Identifier(triggerName)}");
    }
}

/// <summary>只在 SQLite 下有意义的用例（读 sqlite_master、PRAGMA、库文件等）。其他库显式跳过并写明原因。</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SqliteOnlyFactAttribute : Xunit.FactAttribute
{
    public SqliteOnlyFactAttribute(string reason)
    {
        if (!AclTestDb.IsSqlite) Skip = "SQLite 专用：" + reason + "（ACL_TEST_DB=" + AclTestDb.Name + "）";
    }
}

[AttributeUsage(AttributeTargets.Method)]
internal sealed class SqliteOnlyTheoryAttribute : Xunit.TheoryAttribute
{
    public SqliteOnlyTheoryAttribute(string reason)
    {
        if (!AclTestDb.IsSqlite) Skip = "SQLite 专用：" + reason + "（ACL_TEST_DB=" + AclTestDb.Name + "）";
    }
}

namespace ACLPlugins.TestSupport
{
    /// <summary>
    /// 多库测试基类：用例写在继承它的抽象类里，每种库一个子类（构造时传 DbType）。
    /// 子类的库不在 ACL_TEST_DB（可逗号分隔）里时，访问 Db/ConnectionString 会显式跳过并写明原因。
    /// 用例须标 [SkippableFact]/[SkippableTheory]。每个测试实例一个独立库，Dispose 时删除。
    /// </summary>
    public abstract class MultiDbTestBase : IDisposable
    {
        private string? _database;
        private string? _connectionString;
        private SqlSugarClient? _db;
        private readonly string _sqlitePath;

        protected MultiDbTestBase(DbType kind)
        {
            DbKind = kind;
            RequireDb();
            _sqlitePath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"acl_mdb_{Guid.NewGuid():N}.sqlite");
        }

        public DbType DbKind { get; }

        /// <summary>
        /// 子类的库不在 ACL_TEST_DB 里时跳过（Skipped 并写明原因）。构造函数已调用，
        /// 不碰库的用例也不会在别的库的子类里跑；保留给已显式调用它的用例，重复调用无副作用。
        /// </summary>
        protected void RequireDb()
        {
            Xunit.Skip.IfNot(AclTestDb.IsEnabled(DbKind),
                $"ACL_TEST_DB 未包含 {AclTestDb.EnvName(DbKind)}（当前 {Environment.GetEnvironmentVariable("ACL_TEST_DB") ?? "sqlite"}）");
        }

        /// <summary>当前子类对应库的连接串（首次访问时建库）。</summary>
        protected string ConnectionString
        {
            get
            {
                if (_connectionString != null) return _connectionString;
                Xunit.Skip.IfNot(AclTestDb.IsEnabled(DbKind),
                    $"ACL_TEST_DB 未包含 {AclTestDb.EnvName(DbKind)}（当前 {Environment.GetEnvironmentVariable("ACL_TEST_DB") ?? "sqlite"}）");
                if (DbKind == DbType.Sqlite)
                    return _connectionString = $"Data Source={_sqlitePath}";
                _database = AclTestDb.CreateDatabase(DbKind);
                return _connectionString = AclTestDb.ConnFor(DbKind, _database);
            }
        }

        /// <summary>只在列出的库上跑，其他库在结果里显示为 Skipped 并写明原因（须配合 [SkippableFact]/[SkippableTheory]）。</summary>
        protected void SkipUnless(params DbType[] kinds)
        {
            Xunit.Skip.IfNot(Array.IndexOf(kinds, DbKind) >= 0,
                $"只在 {string.Join("/", kinds.Select(AclTestDb.EnvName))} 上跑，当前 {AclTestDb.EnvName(DbKind)}");
        }

        /// <summary>在列出的库上跳过并写明原因（如已知方言限制）。</summary>
        protected void SkipOn(string reason, params DbType[] kinds)
        {
            Xunit.Skip.If(Array.IndexOf(kinds, DbKind) >= 0, $"{AclTestDb.EnvName(DbKind)}: {reason}");
        }

        /// <summary>连到本测试独立库的 SqlSugar 客户端，连接配置与生产同一入口（ConnectionConfigFactory）。</summary>
        protected SqlSugarClient Db => _db ??= new SqlSugarClient(
            ACLPlugins.Data.ConnectionConfigFactory.Create("DefaultConnection", ConnectionString, DbKind));

        public virtual void Dispose()
        {
            _db?.Dispose();
            if (_database != null) AclTestDb.DropDatabase(DbKind, _database);
            try { System.IO.File.Delete(_sqlitePath); } catch { }
            GC.SuppressFinalize(this);
        }
    }

}

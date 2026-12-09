using ACLPlugins.TestSupport;
using SqlSugar;
using Xunit;

namespace ACLPlugins.Content.Tests.MultiDb;

/// <summary>多库测试基类的自检：每种库建表、写一行、读回、删库。也是 MultiDbTestBase 的用法样例。</summary>
public abstract class HarnessRoundTripTests : MultiDbTestBase
{
    protected HarnessRoundTripTests(DbType kind) : base(kind) { }

    [SugarTable("ACL_HARNESS_PROBE")]
    public class Probe
    {
        [SugarColumn(IsPrimaryKey = true)] public long Id { get; set; }
        [SugarColumn(Length = 64)] public string Code { get; set; } = "";
    }

    [SkippableFact]
    public void Creates_Table_Writes_And_Reads_Back()
    {
        Db.CodeFirst.InitTables<Probe>();
        Db.Insertable(new Probe { Id = 1, Code = "A-001" }).ExecuteCommand();
        Assert.Equal("A-001", Db.Queryable<Probe>().Where(p => p.Id == 1).Select(p => p.Code).First());
    }
}

public abstract class HarnessSkipTests : MultiDbTestBase
{
    protected HarnessSkipTests(DbType kind) : base(kind) { }

    /// <summary>SkipUnless 自检：只有 SQLite 子类真正执行，其余显示为 Skipped。</summary>
    [SkippableFact]
    public void SkipUnless_Reports_Skipped_On_Other_Engines()
    {
        SkipUnless(DbType.Sqlite);
        Assert.Equal(DbType.Sqlite, Db.CurrentConnectionConfig.DbType);
    }

    /// <summary>不碰库的用例：没选中的库的子类要在构造时就跳过，而不是跑成 Passed/Failed。</summary>
    [SkippableFact]
    public void Constructor_Skips_Engines_Not_Selected()
    {
        Assert.True(AclTestDb.IsEnabled(DbKind), "构造函数应已跳过未选中的库");
    }
}

public class HarnessSkipTests_Sqlite() : HarnessSkipTests(DbType.Sqlite);
public class HarnessSkipTests_SqlServer() : HarnessSkipTests(DbType.SqlServer);

public class HarnessRoundTripTests_Sqlite() : HarnessRoundTripTests(DbType.Sqlite);
public class HarnessRoundTripTests_SqlServer() : HarnessRoundTripTests(DbType.SqlServer);
public class HarnessRoundTripTests_MySql() : HarnessRoundTripTests(DbType.MySql);
public class HarnessRoundTripTests_Postgres() : HarnessRoundTripTests(DbType.PostgreSQL);
public class HarnessRoundTripTests_Oracle() : HarnessRoundTripTests(DbType.Oracle);

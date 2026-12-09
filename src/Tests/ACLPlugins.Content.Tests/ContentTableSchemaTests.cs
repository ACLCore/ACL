using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Core.Content;
using ACLPlugins.Data.Dialects;
using ACLPlugins.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Content.Tests;

/// <summary>
/// 第 1 步表结构：按 acl-plugin-entity-definition 规范和已批的表清单检查 SYS_CONTENT_*。
/// 看建出来的真实表（每种库一个子类），列信息走 SqlSugar DbMaintenance，索引按各库系统视图读。
/// </summary>
public abstract class ContentTableSchemaTests : MultiDbTestBase
{
    private ContentTestHost? _host;

    protected ContentTableSchemaTests(DbType kind) : base(kind) { }

    private ContentTestHost Host => _host ??= new ContentTestHost(ConnectionString, DbKind);

    private static new ISqlSugarClient Db(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();

    public override void Dispose()
    {
        _host?.Dispose();
        base.Dispose();
    }

    private static string TableName<T>(ISqlSugarClient db) => db.EntityMaintenance.GetEntityInfo<T>().DbTableName;

    private static Dictionary<string, DbColumnInfo> Columns(ISqlSugarClient db, string table)
        => db.DbMaintenance.GetColumnInfosByTableName(table, false)
            .ToDictionary(c => c.DbColumnName, StringComparer.OrdinalIgnoreCase);

    private static bool IsInteger(DbColumnInfo c)
    {
        var t = c.DataType.ToLowerInvariant();
        return t.Contains("int") || (t is "number" or "decimal" && c.DecimalDigits == 0);
    }

    /// <summary>非主键索引：名字 → (是否唯一, 按顺序的列)。</summary>
    private Dictionary<string, (bool Unique, string[] Cols)> Indexes(ISqlSugarClient db, string table)
    {
        var sql = DbKind switch
        {
            DbType.Sqlite => null,
            DbType.SqlServer => $"""
                SELECT i.name AS N, CAST(i.is_unique AS int) AS U, c.name AS C, ic.key_ordinal AS O
                FROM sys.indexes i
                JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE i.object_id = OBJECT_ID(N'{table}') AND i.is_primary_key = 0 AND ic.key_ordinal > 0
                """,
            DbType.MySql => $"""
                SELECT INDEX_NAME AS N, CASE WHEN NON_UNIQUE = 0 THEN 1 ELSE 0 END AS U, COLUMN_NAME AS C, SEQ_IN_INDEX AS O
                FROM information_schema.statistics
                WHERE table_schema = DATABASE() AND table_name = '{table}' AND INDEX_NAME <> 'PRIMARY'
                """,
            DbType.PostgreSQL => $"""
                SELECT i.relname AS N, CASE WHEN ix.indisunique THEN 1 ELSE 0 END AS U, a.attname AS C, k.ord AS O
                FROM pg_index ix
                JOIN pg_class t ON t.oid = ix.indrelid
                JOIN pg_class i ON i.oid = ix.indexrelid
                CROSS JOIN LATERAL unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord)
                JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum
                WHERE t.relname = '{table}' AND NOT ix.indisprimary
                """,
            DbType.Oracle => $"""
                SELECT ui.INDEX_NAME AS N, CASE WHEN ui.UNIQUENESS = 'UNIQUE' THEN 1 ELSE 0 END AS U, uc.COLUMN_NAME AS C, uc.COLUMN_POSITION AS O
                FROM USER_INDEXES ui JOIN USER_IND_COLUMNS uc ON uc.INDEX_NAME = ui.INDEX_NAME
                WHERE ui.TABLE_NAME = '{table}'
                  AND ui.INDEX_NAME NOT IN (SELECT INDEX_NAME FROM USER_CONSTRAINTS WHERE CONSTRAINT_TYPE = 'P' AND INDEX_NAME IS NOT NULL)
                """,
            _ => throw new NotSupportedException(DbKind.ToString())
        };

        var rows = new List<(string N, bool U, string C, long O)>();
        if (sql == null)
        {
            foreach (var name in db.Ado.SqlQuery<string>($"SELECT name FROM pragma_index_list('{table}') WHERE origin <> 'pk'"))
            {
                var unique = db.Ado.GetInt($"SELECT \"unique\" FROM pragma_index_list('{table}') WHERE name = '{name}'") == 1;
                foreach (var dr in db.Ado.GetDataTable($"SELECT seqno, name FROM pragma_index_info('{name}')").Rows.Cast<System.Data.DataRow>())
                    rows.Add((name, unique, (string)dr["name"], Convert.ToInt64(dr["seqno"])));
            }
        }
        else
        {
            foreach (var dr in db.Ado.GetDataTable(sql).Rows.Cast<System.Data.DataRow>())
                rows.Add((Convert.ToString(dr["N"])!, Convert.ToInt32(dr["U"]) == 1, Convert.ToString(dr["C"])!, Convert.ToInt64(dr["O"])));
        }

        return rows.GroupBy(r => r.N, StringComparer.OrdinalIgnoreCase).ToDictionary(
            g => g.Key,
            g => (g.First().U, g.OrderBy(r => r.O).Select(r => r.C).ToArray()),
            StringComparer.OrdinalIgnoreCase);
    }

    private string P(string name) => SqlDialectFactory.For(DbKind).PhysicalName(name);

    private bool Same(IEnumerable<string> actual, IEnumerable<string> expected)
        => actual.SequenceEqual(expected.Select(P), StringComparer.OrdinalIgnoreCase);

    // dr eggbot 确认的最终列：不多不少
    private static readonly string[] ValueColumns =
        { "Id", "ItemId", "ContentType", "OrgId", "EnterpriseId", "FieldId", "Ordinal", "TextValue", "NumberValue", "Flag", "At" };

    [SkippableFact]
    public void Value_Table_Has_Exactly_The_Agreed_Columns()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var cols = Columns(db, TableName<ContentValueRecord>(db));
        var expected = ValueColumns.Select(P).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = expected.Where(c => !cols.ContainsKey(c)).ToList();
        var extra = cols.Keys.Where(c => !expected.Contains(c)).ToList();
        Assert.True(missing.Count == 0 && extra.Count == 0,
            $"SYS_CONTENT_VALUE 列不对。缺: {string.Join(",", missing)}；多: {string.Join(",", extra)}");
    }

    [SkippableFact]
    public void Value_Table_Column_Types()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var cols = Columns(db, TableName<ContentValueRecord>(db));

        Assert.True(cols.TryGetValue(P("FieldId"), out var field) && IsInteger(field) && !field.IsNullable, "FieldId 应是非空 long");
        Assert.True(cols.TryGetValue(P("Ordinal"), out var ordinal) && IsInteger(ordinal) && !ordinal.IsNullable, "Ordinal 应是非空整数");
        Assert.True(cols.TryGetValue(P("OrgId"), out var org) && !org.IsNullable
                    && cols.TryGetValue(P("EnterpriseId"), out var enterprise) && !enterprise.IsNullable,
            "OrgId/EnterpriseId 应存在且非空，默认 '*'");
        Assert.True(cols.TryGetValue(P("NumberValue"), out var number) && number.Length == 28 && number.DecimalDigits == 8,
            $"NumberValue 应显式 decimal(28,8)，实际 {number?.DataType}({number?.Length},{number?.DecimalDigits})");
    }

    [SkippableFact]
    public void SqlServer_TextValue_Is_Varchar_1200_Utf8_Binary()
    {
        SkipUnless(DbType.SqlServer);
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var table = TableName<ContentValueRecord>(db);
        var dt = db.Ado.GetDataTable($"""
            SELECT t.name AS T, c.max_length AS L, c.collation_name AS K
            FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
            WHERE c.object_id = OBJECT_ID(N'{table}') AND c.name = '{SqlDialectFactory.For(DbKind).PhysicalName("TextValue")}'
            """);
        Assert.Equal(1, dt.Rows.Count);
        var row = dt.Rows[0];
        Assert.Equal("varchar", (string)row["T"]);
        Assert.Equal(1200, Convert.ToInt32(row["L"]));
        Assert.EndsWith("_BIN2_UTF8", (string)row["K"], StringComparison.OrdinalIgnoreCase);
    }

    [SkippableFact]
    public void Value_Table_Has_Unique_ItemId_FieldId_Ordinal()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var idx = Indexes(db, TableName<ContentValueRecord>(db));
        Assert.True(idx.Values.Any(i => i.Unique && Same(i.Cols, new[] { "ItemId", "FieldId", "Ordinal" })),
            "缺 (ItemId, FieldId, Ordinal) 唯一约束；现有索引: " + string.Join(",", idx.Keys));
    }

    [SkippableFact]
    public void Value_Table_Indexes_Lead_With_Field_Then_Value_ItemId_Ordinal()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var idx = Indexes(db, TableName<ContentValueRecord>(db));
        var names = string.Join(",", idx.Keys);

        Assert.False(idx.Values.Any(i => Same(i.Cols, new[] { "ItemId" })), "冗余索引 (ItemId) 还在: " + names);
        foreach (var value in new[] { "TextValue", "NumberValue", "Flag", "At" })
        {
            var expected = new[] { "FieldId", value, "ItemId", "Ordinal" };
            Assert.True(idx.Values.Any(i => Same(i.Cols, expected)), $"缺索引 ({string.Join(", ", expected)})；现有索引: {names}");
        }
    }

    /// <summary>ContentSchema 建的索引按配置的物理名落库。</summary>
    [SkippableFact]
    public void Postgres_Content_Schema_Indexes_Use_The_Configured_Physical_Name()
    {
        SkipUnless(DbType.PostgreSQL);
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var physical = SqlDialectFactory.Of(db).PhysicalName;
        var item = Indexes(db, TableName<ContentItemRecord>(db));
        Assert.Contains(item.Keys, name => name == physical("UX_CONTENT_ITEM"));

        var value = Indexes(db, TableName<ContentValueRecord>(db));
        foreach (var name in new[]
        {
            "UX_CONTENT_VALUE", "IX_CONTENT_VALUE_TEXT", "IX_CONTENT_VALUE_NUMBER",
            "IX_CONTENT_VALUE_FLAG", "IX_CONTENT_VALUE_AT"
        })
            Assert.Contains(value.Keys, stored => stored == physical(name));
    }

    [SkippableFact]
    public void Item_Table_Has_Exactly_One_Unique_Index()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var idx = Indexes(db, TableName<ContentItemRecord>(db));
        var uniques = idx.Where(i => i.Value.Unique).Select(i => i.Key).ToList();
        Assert.True(uniques.Count == 1 && uniques[0].StartsWith("UX_", StringComparison.OrdinalIgnoreCase),
            "应只有一个 UX_ 唯一索引，实际: " + string.Join(",", uniques));
    }

    /// <summary>
    /// 列表只查模型索引表：编码、名称各有一个打头的索引，ItemId 收尾（同值时的顺序）。
    /// 没有可筛选字段的模型也有这张表。
    /// </summary>
    [SkippableFact]
    public async Task Model_Index_Table_Has_Code_And_Name_Indexes()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var definitions = scope.ServiceProvider.GetRequiredService<IContentDefinitionManager>();
        await definitions.AlterPartDefinitionAsync("Plain", part => part.WithField<TextField>("Note"));
        await definitions.AlterTypeDefinitionAsync("Plain", type => type.Listable().WithPart("Plain"));
        var typeId = db.Queryable<ContentTypeRecord>().Where(t => t.Code == "Plain").Select(t => t.Id).First();
        var table = ACLPlugins.Data.Dialects.SqlDialectFactory.Of(db).PhysicalName("SYS_CONTENT_IX_" + typeId);
        var idx = Indexes(db, table);
        foreach (var cols in new[] { new[] { "Code", "ItemId" }, new[] { "Name", "Code", "ItemId" } })
            Assert.True(idx.Values.Any(i => !i.Unique && Same(i.Cols, cols)), $"{table} 缺 ({string.Join(", ", cols)}) 索引: " + string.Join(",", idx.Keys));
    }

    /// <summary>乐观并发只用 ETag（Cosmo）：内容行没有 Version 列，ETag 非空。</summary>
    [SkippableFact]
    public void Item_Table_Has_No_Version_And_A_Non_Null_ETag()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var cols = Columns(db, TableName<ContentItemRecord>(db));
        Assert.False(cols.ContainsKey(P("Version")), "SYS_CONTENT_ITEM 不该有 Version 列（并发只用 ETag）");
        Assert.True(cols.TryGetValue(P("ETag"), out var etag) && !etag.IsNullable, "SYS_CONTENT_ITEM 应有非空 ETag 列");
    }

    [SkippableFact]
    public void Item_Table_Has_No_Plain_Type_Code_Index()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var idx = Indexes(db, TableName<ContentItemRecord>(db));
        Assert.False(idx.Values.Any(i => !i.Unique && Same(i.Cols, new[] { "ContentType", "Code" })),
            "冗余的 (ContentType, Code) 普通索引还在（唯一键已覆盖）: " + string.Join(",", idx.Keys));
    }

    [SkippableTheory]
    [InlineData(typeof(ContentItemRecord))]
    [InlineData(typeof(ContentValueRecord))]
    public void Org_Columns_Are_Not_Null_And_Global_Is_Star(Type entity)
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var table = db.EntityMaintenance.GetEntityInfo(entity).DbTableName;
        var cols = Columns(db, table);
        foreach (var name in new[] { "OrgId", "EnterpriseId" })
        {
            Assert.True(cols.TryGetValue(P(name), out var col) && !col.IsNullable, $"{table}.{name} 应 NOT NULL");
            var value = entity.GetProperty(name)?.GetValue(Activator.CreateInstance(entity)) as string;
            Assert.True(value == "*", $"{entity.Name}.{name} 默认值应是 '*'（全局），实际 '{value}'");
        }
    }

    [SkippableFact]
    public void ContentSchema_Ensure_Is_Idempotent_Without_Warnings_And_Rejects_Empty_Org()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        // 第二次调用 Ensure 不应再发 ADD CONSTRAINT / CREATE TRIGGER，也不应产生任何 Warning
        db.Aop.OnLogExecuting = (sql, _) =>
        {
            if (sql.Contains("ADD CONSTRAINT", StringComparison.OrdinalIgnoreCase)
                || sql.Contains("CREATE TRIGGER", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"重复调用 ContentSchema.Ensure 不应重建约束: {sql}");
        };
        ContentSchema.Ensure(db);
        db.Aop.OnLogExecuting = null;

        Assert.ThrowsAny<Exception>(() => db.Insertable(new ContentItemRecord
        {
            Id = ACLPlugins.Core.Framework.EntityRuntime.NextLongId(),
            ContentType = "T", Code = "BLANK_ORG", Name = "BLANK_ORG",
            OrgId = "", EnterpriseId = "*", DataJson = "{}", ETag = "1"
        }).ExecuteCommand());

        Assert.ThrowsAny<Exception>(() => db.Insertable(new ContentValueRecord
        {
            Id = ACLPlugins.Core.Framework.EntityRuntime.NextLongId(),
            ItemId = 1, ContentType = "T", FieldId = 1, Ordinal = 0,
            OrgId = "*", EnterpriseId = ""
        }).ExecuteCommand());
    }

    [SkippableFact]
    public void Reduce_Table_Is_Gone()
    {
        using var scope = Host.CreateScope();
        Assert.False(Db(scope).DbMaintenance.IsAnyTable("SYS_CONTENT_REDUCE", false), "SYS_CONTENT_REDUCE 还在");
        Assert.DoesNotContain(ContentSchema.Tables, t => t.Name == "ContentReduceRecord");
    }

    [SkippableFact]
    public void Every_Content_Table_Has_A_Non_Nullable_Long_Primary_Key()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var problems = new List<string>();
        foreach (var type in ContentSchema.Tables)
        {
            var info = db.EntityMaintenance.GetEntityInfo(type);
            var pk = info.Columns.Where(c => c.IsPrimarykey).ToList();
            if (pk.Count != 1) { problems.Add($"{info.DbTableName}: 主键列数 {pk.Count}"); continue; }
            if (pk[0].IsNullable) problems.Add($"{info.DbTableName}: 主键可空");
            if (pk[0].PropertyInfo.PropertyType != typeof(long)) problems.Add($"{info.DbTableName}: 主键是 {pk[0].PropertyInfo.PropertyType.Name}");
        }
        Assert.True(problems.Count == 0, string.Join("; ", problems));
    }

    /// <summary>回归保护：现有行为已满足（删内容行连同索引行同一事务），防止第 1 步改表时弄坏。</summary>
    [SkippableFact]
    [Trait("Kind", "RegressionGuard")]
    public async Task Removing_An_Item_Deletes_Its_Index_Rows_In_The_Same_Transaction()
    {
        using var scope = Host.CreateScope();
        var db = Db(scope);
        var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);
        var seen = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        await SpeakerLab.SaveAsync(content, "A", 8000, "车间01", online: true, seen, new[] { "X", "Y" });
        var item = await content.GetAsync("Speaker", "A") ?? throw new InvalidOperationException("A 不在");
        Assert.True(await db.Queryable<ContentValueRecord>().ClearFilter().Where(v => v.ItemId == item.Id).CountAsync() > 0);

        // 删主表那一句失败：索引行必须一起回滚，不能留下没有主表的空洞或已删的索引。
        db.Aop.OnLogExecuting = (sql, _) =>
        {
            if (sql.TrimStart().StartsWith("DELETE", StringComparison.OrdinalIgnoreCase)
                && sql.Contains("SYS_CONTENT_ITEM", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("注入失败");
        };
        await Assert.ThrowsAnyAsync<Exception>(() => content.RemoveAsync(item));
        db.Aop.OnLogExecuting = null;
        Assert.True(await db.Queryable<ContentValueRecord>().ClearFilter().Where(v => v.ItemId == item.Id).CountAsync() > 0,
            "删主表失败后索引行没有回滚");
        Assert.NotNull(await content.GetAsync("Speaker", "A"));

        await content.RemoveAsync(item);
        Assert.Null(await content.GetAsync("Speaker", "A"));
        Assert.Equal(0, await db.Queryable<ContentValueRecord>().ClearFilter().Where(v => v.ItemId == item.Id).CountAsync());
    }
}

public class ContentTableSchemaTests_Sqlite() : ContentTableSchemaTests(DbType.Sqlite);
public class ContentTableSchemaTests_SqlServer() : ContentTableSchemaTests(DbType.SqlServer);
public class ContentTableSchemaTests_MySql() : ContentTableSchemaTests(DbType.MySql);
public class ContentTableSchemaTests_Postgres() : ContentTableSchemaTests(DbType.PostgreSQL);
public class ContentTableSchemaTests_Oracle() : ContentTableSchemaTests(DbType.Oracle);

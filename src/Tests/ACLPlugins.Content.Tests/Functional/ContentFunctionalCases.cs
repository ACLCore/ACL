using ACLPlugins.Content.Metadata;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Core.Content;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Content.Tests.Functional;

/// <summary>
/// #39 功能用例（/workspace/qms3/developers_functional_cases_39.md）。全部用例在这里，每个库一个子类。
/// 只针对某个库的用例（S0-02/03/05、Q09）用 SkipUnless 在别的库上显示为 Skipped 并写明原因，不算通过。
/// </summary>
public abstract class ContentFunctionalCases : ContentFunctionalTestsBase
{
    protected ContentFunctionalCases(DbType kind) : base(kind) { }

    // ───────────── 第 0 步 ─────────────

    [SkippableFact]
    public void S0_01_Engine_Matrix_Includes_All_Five_Databases()
    {
        RequireDb();
        foreach (var name in new[] { "Sqlite", "SqlServer", "PostgreSQL", "MySql", "Oracle" })
            Assert.Contains(name, ContentEngine.Names);
    }

    // S0_02（序列）和 S0_03（模块目录表结构）已删：Content.Tests 引用不了 Foundation（和 Rbac 的实体重名），
    // 同样的检查在 ACLPlugins.Tests/Dialect/DialectFoundationTests.cs 里，五个库都跑：
    // Sequence_Provider_Increments_Per_Reset_Key、Module_Catalog_Schema_Is_Idempotent。

    [SkippableFact]
    public async Task S0_04_Index_Query_Quotes_Identifiers_In_The_Dialect()
    {
        var content = await ContentAsync();
        await SaveAsync(content, "A", f: "x");
        var log = await CaptureAsync(() => content.ListPageAsync(Type, new ContentListQuery { FilterField = "F", FilterValue = "x" }));
        var sql = string.Join("\n", log.Select(l => l.Sql));
        // 裁定（2026-10-10）：MySQL、SQLite 本身接受反引号（SQLite 的反引号由 SqlSugar 生成，不自写提供程序），
        // 只对 PostgreSQL、Oracle、SQL Server 检查不出现反引号。
        if (Dialect is DbType.PostgreSQL or DbType.Oracle or DbType.SqlServer)
            Assert.DoesNotContain("`", sql);
        if (Dialect == DbType.Oracle) Assert.DoesNotContain("@", sql);
    }

    [SkippableFact]
    public void S0_05_SqlServer_Primary_Keys_Are_Not_Nullable()
    {
        SkipUnless(DbType.SqlServer);
        var nullable = Db.Ado.GetInt(@"SELECT COUNT(1) FROM sys.index_columns ic JOIN sys.indexes i ON i.object_id=ic.object_id AND i.index_id=ic.index_id
            JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.is_primary_key=1 AND c.is_nullable=1");
        Assert.Equal(0, nullable);
    }

    [SkippableFact]
    public async Task S0_06_Chinese_And_Emoji_Round_Trip()
    {
        var content = await ContentAsync();
        const string text = "中文测试😀";
        var item = await SaveAsync(content, "CN", f: text, note: text);
        Db.Ado.ExecuteCommand($"UPDATE {I("SYS_CONTENT_ITEM")} SET {I("Name")} = @n WHERE {I("Id")} = @id", new { n = text, id = item.Id });
        Assert.Equal(text, Db.Ado.GetString($"SELECT {I("Name")} FROM {I("SYS_CONTENT_ITEM")} WHERE {I("Id")} = @id", new { id = item.Id }));
        Assert.Equal(text, JsonField(item.Id, "Note"));
        Assert.Contains(TextIndex(item.Id), v => v.Equals(text, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("?", JsonField(item.Id, "Note"));
    }

    // ───────────── 第 1 步：表结构 ─────────────

    [SkippableFact]
    public void S1_T01_Item_Uses_ETag_Not_Version_One_Value_Table_No_Reduce()
    {
        // 裁决：值只放一张 SYS_CONTENT_VALUE（不是四张按类型分的值表），四种值靠四个值索引区分。
        // 乐观并发只用 ETag，内容行不加 Version 列；内容行保留审计列，值表没有审计列。
        // 只用库的元数据断言，不引用实现后才有的实体属性，测试提交在改实现前也能编译。
        var item = Columns("SYS_CONTENT_ITEM").ToDictionary(c => c.DbColumnName, StringComparer.OrdinalIgnoreCase);
        Assert.False(item.ContainsKey(P("Version")), "SYS_CONTENT_ITEM 不应有 Version 列，并发只用 ETag");
        Assert.True(item.TryGetValue(P("ETag"), out var etag) && !etag.IsNullable, "SYS_CONTENT_ITEM.ETag 应存在且 NOT NULL");
        foreach (var audit in new[] { "CreatedAt", "CreatedBy", "UpdatedAt", "UpdatedBy" })
            Assert.True(item.TryGetValue(P(audit), out _), $"SYS_CONTENT_ITEM 缺审计列 {audit}");
        var valueTables = AllIndexTables().Where(t => !t.Equals("SYS_CONTENT_REDUCE", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.True(valueTables.Count == 1 && valueTables[0].Equals(ValueTable, StringComparison.OrdinalIgnoreCase),
            $"值表应只有一张 {ValueTable}，实际: [{string.Join(",", valueTables)}]");
        var cols = Columns(ValueTable).Select(c => c.DbColumnName).ToList();
        var expectedCols = ValueTableColumns.Select(P).ToList();
        var missing = expectedCols.Where(c => !cols.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        var extra = cols.Where(c => !expectedCols.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        Assert.True(missing.Count == 0 && extra.Count == 0,
            $"{ValueTable} 列不对。缺: [{string.Join(",", missing)}]；多余（FieldCode/Text/Number/ETag/审计列都不应有）: [{string.Join(",", extra)}]");
        Assert.DoesNotContain(Tables(), t => t.Equals("SYS_CONTENT_REDUCE", StringComparison.OrdinalIgnoreCase));
        Assert.Null(FindType("ContentReduceRecord"));
    }

    [SkippableFact]
    public async Task S1_T02_Value_Table_Unique_ItemId_FieldId_Ordinal_And_Four_Value_Indexes()
    {
        var idx = Indexes(ValueTable);
        var names = string.Join("; ", idx.Select(i => $"{i.Key}({string.Join(",", i.Value.Cols)}){(i.Value.Unique ? " UNIQUE" : "")}"));
        Assert.True(idx.Values.Any(i => i.Unique && SameCols(i.Cols, new[] { "ItemId", "FieldId", "Ordinal" })),
            $"{ValueTable} 缺唯一约束 (ItemId, FieldId, Ordinal)；现有索引: {names}");
        foreach (var value in TypedValueColumns)
        {
            // FieldId 打头（全局唯一，已定模型），值、ItemId、Ordinal 跟着：筛选按 (FieldId, 值) 定位，排序按值有序扫（见 ContentSchema）
            var expected = new[] { "FieldId", value, "ItemId", "Ordinal" };
            Assert.True(idx.Values.Any(i => SameCols(i.Cols, expected)), $"缺值索引 ({string.Join(", ", expected)})；现有索引: {names}");
        }

        // 行为上也要拒绝重复的 (ItemId, FieldId, Ordinal)。
        var content = await ContentAsync();
        await SaveAsync(content, "A", f: "x", n: 1, refs: new[] { "r" });
        Assert.True(Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(ValueTable)}") > 0, $"{ValueTable} 没有写入任何值");
        DbAssert.AssertDbConstraintViolation(() => DuplicateFirstRow(ValueTable));
    }

    [SkippableFact]
    public void S1_T03_Org_And_Enterprise_Not_Null_And_Default_Is_Not_Empty()
    {
        RequireDb();
        Assert.NotEqual("", new ContentItemRecord().OrgId);
        Assert.NotEqual("", new ContentItemRecord().EnterpriseId);
        foreach (var t in new[] { "SYS_CONTENT_ITEM", ValueTable })
        {
            var c = Columns(t);
            foreach (var col in new[] { "OrgId", "EnterpriseId" })
            {
                var info = c.FirstOrDefault(x => x.DbColumnName.Equals(P(col), StringComparison.OrdinalIgnoreCase));
                Assert.True(info != null && !info.IsNullable, $"{t}.{col} 应为 NOT NULL");
            }
        }
    }

    [SkippableFact]
    public async Task S1_T04_Large_Json_With_Chinese_Round_Trips()
    {
        var content = await ContentAsync();
        var big = string.Concat(Enumerable.Repeat("质量检验记录ABC", 4000)); // ≈ 50KB+ UTF-8
        var item = await SaveAsync(content, "BIG", note: big);
        var loaded = await content.GetByIdAsync(item.Id);
        Assert.Equal(big, loaded!.Get<ContentPart>(Type)!.Get<TextField>("Note")!.Text);
    }

    [SkippableFact]
    public async Task S1_T05_TextValue_Holds_1200_Utf8_Bytes_With_Composite_Index()
    {
        var content = await ContentAsync();
        var emoji = string.Concat(Enumerable.Repeat("😀", 300)); // 1200 字节
        var item = await SaveAsync(content, "E", f: emoji);
        Assert.True(Tables().Any(t => Has(Columns(t), "TextValue")), "没有带 TextValue 列的文本索引表");
        Assert.Contains(emoji, TextIndex(item.Id));
        if (Dialect == DbType.SqlServer)
        {
            Assert.True(Db.Ado.GetInt("SELECT CAST(SERVERPROPERTY('ProductMajorVersion') AS int)") >= 15, "SQL Server 需 2019+");
            var collation = Db.Ado.GetString($"SELECT collation_name FROM sys.columns WHERE name = '{P("TextValue")}'");
            Assert.Equal("Latin1_General_100_BIN2_UTF8", collation);
        }
    }

    [SkippableFact]
    public async Task S1_T06_Number_Keeps_Decimal_28_8()
    {
        SkipOn("SQLite 把 decimal 存为双精度，数值索引只用于筛选排序，准确值以 JSON 为准", DbType.Sqlite);
        var content = await ContentAsync();
        var value = 12345678901234567890.12345678m;
        var item = await SaveAsync(content, "N", n: value);
        Assert.Equal(value, Assert.Single(NumberIndex(item.Id)));
    }

    [SkippableFact]
    public async Task S1_T07_Ordinals_Coexist_Duplicate_Rejected()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "M", refs: new[] { "a", "b" });
        var table = NewIndexTables().FirstOrDefault(t =>
            Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(t)} WHERE {I("ItemId")} = @id", new { id = item.Id }) >= 2);
        Assert.True(table != null, "没有带 Ordinal 的索引表存下这两个值");
        var ords = Db.Ado.SqlQuery<int>($"SELECT {I("Ordinal")} FROM {I(table)} WHERE {I("ItemId")} = @id ORDER BY {I("Ordinal")}", new { id = item.Id });
        Assert.Equal(new[] { 0, 1 }, ords);
        DbAssert.AssertDbConstraintViolation(() => DuplicateFirstRow(table!));
        Assert.Equal(2, Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(table)} WHERE {I("ItemId")} = @id", new { id = item.Id }));
    }

    [SkippableFact]
    public async Task S1_T08_Session_Without_Org_Is_Rejected()
    {
        await ContentAsync();
        var withOrg = ContentAs("ORG1", null);
        await SaveAsync(withOrg, "A", f: "x");
        await SaveAsync(withOrg, "B", f: "y");

        // 同一个用户，会话里没有组织
        var content = ContentAs(null, null);
        IReadOnlyList<ContentItem> seen = Array.Empty<ContentItem>();
        var readError = await Record.ExceptionAsync(async () =>
            seen = (await content.ListPageAsync(Type, new ContentListQuery())).Items);
        Assert.True(readError != null || seen.Count == 0, $"缺组织的会话读到了 {seen.Count} 行");

        var before = Db.Ado.GetInt($"SELECT COUNT(1) FROM {I("SYS_CONTENT_ITEM")}");
        var writeError = await Record.ExceptionAsync(() => SaveAsync(content, "C", f: "z"));
        Assert.True(writeError != null, "缺组织的会话写入成功了");
        Assert.Equal(before, Db.Ado.GetInt($"SELECT COUNT(1) FROM {I("SYS_CONTENT_ITEM")}"));
    }

    [SkippableFact]
    public async Task S1_T09_Global_Rows_Are_Star_And_Filter_Is_Org_In_Session_Or_Star()
    {
        await ContentAsync();
        var content = ContentAs("X", null); // 组织只来自会话，客户端不能传（TestSession：库过滤器与仓储同一会话）
        var global = await SaveAsync(content, "G", f: "x");
        var own = await SaveAsync(content, "O", f: "x");
        var other = await SaveAsync(content, "Z", f: "x");
        SetScope(global.Id, "*", "*");
        SetScope(own.Id, "X", "*");
        SetScope(other.Id, "Y", "*");
        ContentItemPage page = null!;
        var log = await CaptureAsync(async () => page = await content.ListPageAsync(Type, new ContentListQuery()));
        Assert.Equal(new[] { "G", "O" }, page.Items.Select(i => i.Code).OrderBy(c => c).ToArray());
        var sql = string.Join("\n", log.Select(l => l.Sql));
        Assert.DoesNotMatch(@"OrgId\W*\s*=\s*N?''", sql);
        Assert.DoesNotMatch(@"OrgId\W*\s+IS\s+NULL", sql);
    }

    [SkippableFact]
    public async Task S1_D01_Delete_Failure_Rolls_Back_Item_And_Index()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "D", f: "x", n: 1, refs: new[] { "r" });
        var rows = IndexRowCount(item.Id);
        Assert.True(rows > 0);
        Db.Aop.OnLogExecuting = (sql, _) =>
        {
            if (Regex.IsMatch(sql, @"DELETE\s+FROM\s+\W?SYS_CONTENT_ITEM\b", RegexOptions.IgnoreCase))
                throw new InjectedFaultException("注入失败");
        };
        await Assert.ThrowsAsync<InjectedFaultException>(() => content.RemoveAsync(item));
        Db.Aop.OnLogExecuting = null;
        Assert.Equal(1, Db.Ado.GetInt($"SELECT COUNT(1) FROM {I("SYS_CONTENT_ITEM")} WHERE {I("Id")} = @id", new { id = item.Id }));
        Assert.Equal(rows, IndexRowCount(item.Id));
    }

    [SkippableFact]
    public async Task S1_D02_Delete_Removes_All_Index_Rows()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "D", f: "x", n: 1, refs: new[] { "r" });
        await content.RemoveAsync(item);
        Assert.Equal(0, IndexRowCount(item.Id));
    }

    // ───────────── 第 3 步：查询 ─────────────

    private async Task<IContentManager> SeedAsync(int count)
    {
        var content = await ContentAsync();
        for (var i = 0; i < count; i++)
            await SaveAsync(content, $"C{i:D4}", f: i % 2 == 0 ? "even" : "odd");
        return content;
    }

    /// <summary>不要总数时：一条查模型索引表取这一页的 ItemId，一条按主键取这些内容行。</summary>
    [SkippableFact]
    public async Task Q01_One_Page_Without_Total_Is_One_Index_Query_And_One_Key_Lookup()
    {
        var content = await SeedAsync(500);
        var query = With(new ContentListQuery { FilterField = "F", FilterValue = "even" }, "IncludeTotal", false);
        var log = await CaptureAsync(() => content.ListPageAsync(Type, query));
        var all = string.Join("\n---\n", log.Select(l => l.Sql));
        Assert.True(log.Count == 2, $"期望 2 条命令，实际 {log.Count}:\n{all}");
        Assert.True(log[0].Sql.Contains("SYS_CONTENT_IX_", StringComparison.OrdinalIgnoreCase)
                    && !log[0].Sql.Contains("SYS_CONTENT_ITEM", StringComparison.OrdinalIgnoreCase), all);
        Assert.True(log[1].Sql.Contains("SYS_CONTENT_ITEM", StringComparison.OrdinalIgnoreCase), all);
    }

    [SkippableFact]
    public async Task Q02_Total_Below_The_Cap_Is_Exact()
    {
        var content = await SeedAsync(500);
        var page = await content.ListPageAsync(Type, new ContentListQuery { FilterField = "F", FilterValue = "even" });
        Assert.Equal(250, page.Total);
        Assert.False(page.TotalCapped);
    }

    [SkippableFact]
    public async Task Q02_Total_Stops_At_The_Cap_And_Says_So()
    {
        var content = await ContentAsync();
        Db.Insertable(Enumerable.Range(0, 10_050).Select(i => new ContentItemRecord
        {
            Id = ACLPlugins.Core.Framework.EntityRuntime.NextLongId(),
            ContentType = Type, Code = $"K{i:D5}", Name = $"K{i:D5}", OrgId = "*", EnterpriseId = "*",
            DataJson = "{}", ETag = Guid.NewGuid().ToString("N")
        }).ToList()).PageSize(500).ExecuteCommand();
        await RebuildAsync(Rebuilder(), 5000);

        var page = await content.ListPageAsync(Type, new ContentListQuery { Take = 25 });

        Assert.Equal(10_000, page.Total);
        Assert.True(page.TotalCapped);
        Assert.Equal("K00000", page.Items[0].Code);
        Assert.Equal(25, page.Items.Count);
    }

    [SkippableFact]
    public async Task Q03_Take_Is_Capped_At_200()
    {
        var content = await SeedAsync(300);
        var page = await content.ListPageAsync(Type, new ContentListQuery { Take = 500 });
        Assert.Equal(200, page.Items.Count);
    }

    [SkippableFact]
    public async Task Q04_Where_And_Order_By_Never_Touch_DataJson()
    {
        var content = await SeedAsync(5);
        var log = await CaptureAsync(() => content.ListPageAsync(Type, new ContentListQuery { FilterField = "F", FilterValue = "even", Sort = "F" }));
        foreach (var (sql, _) in log)
        {
            var at = sql.IndexOf(" WHERE ", StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;
            Assert.DoesNotContain("DataJson", sql[at..], StringComparison.OrdinalIgnoreCase);
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Q05_Server_Sort_Is_Stable_Across_Pages(bool descending)
    {
        var content = await ContentAsync();
        var data = Enumerable.Range(0, 30).Select(i => (Code: $"K{i:D2}", F: $"v{i % 7}")).ToList();
        foreach (var d in data.OrderBy(_ => Guid.NewGuid())) await SaveAsync(content, d.Code, f: d.F);
        // 同值平局按 ItemId（创建先后），不要求按 Code；只验稳定 + 翻页拼起来与整次取出一致、不重不漏。
        var full1 = (await content.ListPageAsync(Type, new ContentListQuery { Sort = "F", Descending = descending, Take = 100 })).Items.Select(i => i.Id).ToList();
        var full2 = (await content.ListPageAsync(Type, new ContentListQuery { Sort = "F", Descending = descending, Take = 100 })).Items.Select(i => i.Id).ToList();
        Assert.Equal(30, full1.Count);
        Assert.Equal(full1, full2);
        var paged = new List<long>();
        for (var p = 0; p < 3; p++)
            paged.AddRange((await content.ListPageAsync(Type, new ContentListQuery { Sort = "F", Descending = descending, Skip = p * 10, Take = 10 })).Items.Select(i => i.Id));
        Assert.Equal(full1, paged);
        Assert.Equal(30, paged.Distinct().Count());
    }

    [Fact(Skip = "Q06 浏览器 E2E，手工/Playwright 跑：内容列表页点 F 列升/降序翻到第 2、3 页，断言请求带 sort/desc 且三页拼起来顺序正确。见用例清单 Q06。")]
    public void Q06_Browser_Sort_Is_Sent_To_Server_Manual_E2E() { }

    [SkippableFact]
    public async Task Q07_Sort_Uses_Index_Join_Not_Correlated_Min()
    {
        var content = await SeedAsync(30);
        var log = await CaptureAsync(() => content.ListPageAsync(Type, new ContentListQuery { Sort = "F" }));
        Assert.DoesNotContain(log, l => Regex.IsMatch(l.Sql, @"\bMIN\s*\(", RegexOptions.IgnoreCase));
    }

    [SkippableFact]
    public async Task Q08_Same_Query_Builds_Same_Sql_And_Parameter_Names()
    {
        var content = await SeedAsync(3);
        var q = new ContentListQuery { Filters = new[] { new ContentColumnFilter { Field = "F", Values = new[] { "even" } } } };
        var a = await CaptureAsync(() => content.ListPageAsync(Type, q));
        var b = await CaptureAsync(() => content.ListPageAsync(Type, q));
        Assert.Equal(a.Select(x => x.Sql), b.Select(x => x.Sql));
        Assert.Equal(a.SelectMany(x => x.Params), b.SelectMany(x => x.Params));
    }

    [SkippableFact]
    public async Task Q09_Filter_And_Sort_Run_On_Oracle()
    {
        SkipUnless(DbType.Oracle);
        var content = await SeedAsync(5);
        var page = await content.ListPageAsync(Type, new ContentListQuery { FilterField = "F", FilterValue = "even", Sort = "F" });
        Assert.Equal(3, page.Items.Count);
    }

    [SkippableFact]
    public async Task Q10_Filter_With_Max_Values()
    {
        // 主线评审 #6：一列最多 ContentListQuery.MaxFilterValues（500）个取值，超出在入口拒绝（见 FilterValueLimitTests）
        var content = await SeedAsync(20);
        var values = Enumerable.Range(0, ContentListQuery.MaxFilterValues - 1).Select(i => "v" + i).Append("odd").ToArray();
        var page = await content.ListPageAsync(Type, new ContentListQuery
        {
            Take = 200,
            Filters = new[] { new ContentColumnFilter { Field = "F", Values = values } }
        });
        Assert.Equal(10, page.Items.Count);
    }

    /// <summary>
    /// 补回 de79862 的覆盖，按每条 SQL 2000 个参数的预算（ContentIndexQuery.MaxParametersPerStatement）：
    /// 4 列 × 497 个值，页查询自身 4×498+6 = 1998 个参数（刚好不超），页查询 + 嵌入的总数子查询会翻倍到约 4000，
    /// 必须把总数拆成单独的 COUNT，且每条语句都不超过 2000。拆分逻辑与库无关，五个库都断言。
    /// </summary>
    [SkippableFact]
    public async Task Q10b_Multi_Column_Filters_Near_2000_Params_Split_Count()
    {
        const int columns = 4, perColumn = 497;
        await ContentAsync();
        var definitions = Services.GetRequiredService<IContentDefinitionManager>();
        var names = Enumerable.Range(1, columns).Select(i => "M" + i).ToArray();
        await definitions.AlterPartDefinitionAsync(Type, part =>
        {
            foreach (var n in names) part.WithField<TextField>(n, f => f.WithDisplayName(n).Filterable());
        });
        var content = ContentAs("X", null);
        async Task Seed(string code, Func<string, string> value)
        {
            var item = await content.NewAsync(Type);
            item.Code = code; item.Name = code;
            item.Alter<ContentPart>(Type, part => { foreach (var n in names) part.Alter<TextField>(n, x => x.Text = value(n)); });
            await content.CreateAsync(item);
        }
        for (var i = 0; i < 3; i++) await Seed($"HIT{i}", n => "hit-" + n);
        // 每条只差一列：任何一列筛选没生效都会把它放进结果
        foreach (var miss in names) await Seed("MISS-" + miss, n => n == miss ? "other" : "hit-" + n);

        var filters = names.Select(n => new ContentColumnFilter
        {
            Field = n,
            Values = Enumerable.Range(0, perColumn - 1).Select(i => $"{n}-dummy{i}").Append("hit-" + n).ToArray()
        }).ToArray();
        var query = With(new ContentListQuery { Take = 200, Filters = filters }, "IncludeTotal", true);
        ContentItemPage page = null!;
        var log = await CaptureAsync(async () => page = await content.ListPageAsync(Type, query));

        Assert.Equal(new[] { "HIT0", "HIT1", "HIT2" }, page.Items.Select(i => i.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray());
        Assert.Equal(3, page.Total);
        var paramsTotal = log.Sum(l => l.Params.Length);
        Assert.True(paramsTotal > 2000, $"用例没把参数顶过 2000，实际合计 {paramsTotal}");
        var worst = log.Max(l => l.Params.Length);
        Assert.True(worst <= 2000, $"有语句带了 {worst} 个参数，超过每条 2000 的预算");
        Assert.True(log.Count >= 2, $"总数应拆成单独的 COUNT，实际只有 {log.Count} 条语句");
        Assert.Contains(log, l => Regex.IsMatch(l.Sql, @"COUNT\s*\(", RegexOptions.IgnoreCase)
            && !l.Sql.Contains("DataJson", StringComparison.OrdinalIgnoreCase));
    }

    [SkippableFact]
    public async Task Q11_Empty_Text_Filter_Is_Consistent()
    {
        // 设计决定 0006：单值字段在模型索引表里一列，空串和缺失都是 NULL（格子上都是空白，五个库一致，Oracle 本来就把 '' 当 NULL）；
        // 筛「空」两者都命中。JSON 仍保留 ""。
        var content = await ContentAsync();
        var empty = await SaveAsync(content, "EMPTY", f: "");
        var none = await SaveAsync(content, "NONE");
        await SaveAsync(content, "X", f: "x");
        var page = await content.ListPageAsync(Type, new ContentListQuery
        {
            Filters = new[] { new ContentColumnFilter { Field = "F", Values = new[] { "" } } }
        });
        Assert.Equal(new[] { "EMPTY", "NONE" }, page.Items.Select(i => i.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray());
        Assert.Empty(TextIndex(empty.Id));
        Assert.Empty(TextIndex(none.Id));
        Assert.Equal("", JsonField(empty.Id, "F"));
    }

    /// <summary>日期筛选：同一时刻的不同写法都命中；没有日期的行不命中；只走保存路径，不手工插值行。</summary>
    [SkippableFact]
    public async Task Q16_Date_Filter_Matches_Same_Instant_In_Any_Notation()
    {
        await ContentAsync();
        var definitions = Services.GetRequiredService<IContentDefinitionManager>();
        await definitions.AlterPartDefinitionAsync(Type, part => part.WithField<DateTimeField>("D", f => f.WithDisplayName("日期").Filterable()));
        var content = ContentAs("X", null);
        async Task<ContentItem> Dated(string code, DateTime? d)
        {
            var item = await content.NewAsync(Type);
            item.Code = code; item.Name = code;
            item.Alter<ContentPart>(Type, part => { if (d != null) part.Alter<DateTimeField>("D", x => x.Value = d); });
            await content.CreateAsync(item);
            return item;
        }
        await Dated("D1", new DateTime(2024, 2, 5, 0, 0, 0, DateTimeKind.Utc));
        await Dated("D2", new DateTime(2024, 2, 6, 0, 0, 0, DateTimeKind.Utc));
        await Dated("D3", null);

        async Task<string[]> Find(params string[] values) => (await content.ListPageAsync(Type, new ContentListQuery
        {
            Filters = new[] { new ContentColumnFilter { Field = "D", Values = values } }
        })).Items.Select(i => i.Code).OrderBy(c => c).ToArray();

        Assert.Equal(new[] { "D1" }, await Find("2024-02-05T00:00:00Z"));
        Assert.Equal(new[] { "D1" }, await Find("2024-02-05T08:00:00+08:00"));
        Assert.Equal(new[] { "D1" }, await Find("2024-02-05T00:00:00.000Z"));
        Assert.Equal(new[] { "D1", "D2" }, await Find("2024-02-05T00:00:00Z", "2024-02-06T00:00:00Z"));
        Assert.Empty(await Find("2024-02-07T00:00:00Z"));
    }

    [SkippableFact]
    public async Task Q12_Code_Filter_Returns_Own_And_Star_Rows()
    {
        await ContentAsync();
        var content = ContentAs("X", null); // 组织只来自会话，客户端不能传（TestSession：库过滤器与仓储同一会话）
        var g = await SaveAsync(content, "A", f: "x");
        SetScope(g.Id, "*", "*");
        var o = await SaveAsync(content, "A1", f: "x");
        SetScope(o.Id, "X", "*");
        ContentItemPage page = null!;
        var log = await CaptureAsync(async () => page = await content.ListPageAsync(Type, new ContentListQuery { Code = "A" }));
        Assert.Equal(new[] { "A", "A1" }, page.Items.Select(i => i.Code).OrderBy(c => c).ToArray());
        Assert.DoesNotMatch(@"OrgId\W*\s*=\s*N?''", string.Join("\n", log.Select(l => l.Sql)));
    }

    public static readonly string[] Q13Values =
        { "Apple", "apple", "Äpfel", "banana ", "李", "张", "中文A", "中文a", "\uFF21", "\U0001F600" };

    [SkippableFact]
    public async Task Q13_Sort_And_Filter_Follow_Lowercase_Utf8_Byte_Order()
    {
        var content = await ContentAsync();
        var codes = new Dictionary<string, string>();
        for (var i = 0; i < Q13Values.Length; i++)
        {
            codes[$"T{i:D2}"] = Q13Values[i];
            await SaveAsync(content, $"T{i:D2}", f: Q13Values[i]);
        }
        var got = (await content.ListPageAsync(Type, new ContentListQuery { Sort = "F", Take = 50 })).Items.Select(i => i.Code).ToList();
        var expected = codes.OrderBy(kv => Utf8(kv.Value.ToLowerInvariant()), ByteOrder.Instance)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key).ToList();
        Assert.Equal(expected, got);
        // 张(U+5F20) 在 李(U+674E) 前；Ａ(U+FF21) 在 😀(U+1F600) 前
        Assert.True(got.IndexOf("T05") < got.IndexOf("T04"));
        Assert.True(got.IndexOf("T08") < got.IndexOf("T09"));

        var apple = await content.ListPageAsync(Type, new ContentListQuery { FilterField = "F", FilterValue = "Apple" });
        Assert.Equal(new[] { "T00", "T01" }, apple.Items.Select(i => i.Code).OrderBy(c => c).ToArray());
        var li = await content.ListPageAsync(Type, new ContentListQuery { FilterField = "F", FilterValue = "李" });
        Assert.Equal("T04", Assert.Single(li.Items).Code);
        var stored = TextIndex(apple.Items.Single(i => i.Code == "T00").Id);
        Assert.Contains("apple", stored);
    }

    [SkippableTheory]
    [InlineData(1199, 1199)]
    [InlineData(1200, 1200)]
    [InlineData(1201, 1200)]
    public async Task Q14_Ascii_Text_Is_Truncated_At_1200_Bytes(int length, int indexed)
    {
        var content = await ContentAsync();
        var text = new string('a', length);
        var item = await SaveAsync(content, "L", f: text);
        Assert.Equal(text, JsonField(item.Id, "F"));
        Assert.Equal(new string('a', indexed), Assert.Single(TextIndex(item.Id)));
    }

    [SkippableFact]
    public async Task Q14_Multibyte_Char_Straddling_1200_Is_Dropped_Whole()
    {
        var content = await ContentAsync();
        var text = new string('a', 1198) + "测" + "tail"; // 测 占 1199–1201 字节
        var item = await SaveAsync(content, "S", f: text);
        Assert.Equal(text, JsonField(item.Id, "F"));
        var stored = Assert.Single(TextIndex(item.Id));
        Assert.Equal(new string('a', 1198), stored);
        Assert.DoesNotContain('\uFFFD', stored);
    }

    [SkippableTheory]
    [InlineData("测", 400, 400)]
    [InlineData("测", 401, 400)]
    [InlineData("\U0001F600", 300, 300)]
    [InlineData("\U0001F600", 301, 300)]
    public async Task Q15_Multibyte_Text_Is_Truncated_On_Char_Boundary(string unit, int count, int indexedCount)
    {
        var content = await ContentAsync();
        var text = string.Concat(Enumerable.Repeat(unit, count));
        var item = await SaveAsync(content, "U", f: text);
        Assert.Equal(text, JsonField(item.Id, "F"));
        var stored = Assert.Single(TextIndex(item.Id));
        Assert.True(Utf8(stored).Length <= 1200, $"索引 {Utf8(stored).Length} 字节 > 1200");
        Assert.Equal(string.Concat(Enumerable.Repeat(unit, indexedCount)), stored);
        Assert.False(stored.Length > 0 && char.IsHighSurrogate(stored[^1]), "末尾是孤立代理项");
    }

    // ───────────── 第 4 步：保存 ─────────────

    [SkippableFact]
    public async Task W01_Unchanged_Update_Writes_No_Index_And_Keeps_ETag()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "W", f: "x", n: 1, refs: new[] { "a", "b" });
        var loaded = await content.GetByIdAsync(item.Id);
        var etag = loaded!.ETag;
        var log = await CaptureAsync(() => content.UpdateAsync(loaded));
        var writes = log.Where(l => Regex.IsMatch(l.Sql, @"^\s*(INSERT|DELETE|UPDATE)\b", RegexOptions.IgnoreCase)).Select(l => l.Sql).ToList();
        Assert.True(writes.Count == 0, $"原样保存仍有 {writes.Count} 条写命令:\n{string.Join("\n---\n", writes)}");
        Assert.Equal(etag, (await content.GetByIdAsync(item.Id))!.ETag);
    }

    [SkippableFact]
    public async Task W02_Changed_Field_Replaces_Index()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "W", f: "old");
        var loaded = (await content.GetByIdAsync(item.Id))!;
        loaded.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "new"));
        await content.UpdateAsync(loaded);
        Assert.Equal(0, (await content.ListPageAsync(Type, new ContentListQuery { FilterField = "F", FilterValue = "old" })).Total);
        Assert.Equal(1, (await content.ListPageAsync(Type, new ContentListQuery { FilterField = "F", FilterValue = "new" })).Total);
        Assert.Equal(new[] { "new" }, TextIndex(item.Id));
    }

    [SkippableFact]
    public async Task W02_Renamed_Code_And_Name_Are_Listed_By_The_New_Values()
    {
        var content = await ContentAsync();
        await SaveAsync(content, "B", f: "x");
        var item = await SaveAsync(content, "A", f: "x");
        var loaded = (await content.GetByIdAsync(item.Id))!;
        loaded.Code = "C";
        loaded.Name = "renamed";
        await content.UpdateAsync(loaded);

        Assert.Equal(new[] { "B", "C" }, (await content.ListPageAsync(Type, new ContentListQuery())).Items.Select(i => i.Code));
        Assert.Equal(1, (await content.ListPageAsync(Type, new ContentListQuery { Filters = new[] { new ContentColumnFilter { Field = "code", Values = new[] { "C" } } } })).Total);
        Assert.Equal(0, (await content.ListPageAsync(Type, new ContentListQuery { Code = "A" })).Total);
        Assert.Equal(1, (await content.ListPageAsync(Type, new ContentListQuery { Filters = new[] { new ContentColumnFilter { Field = "name", Values = new[] { "renamed" } } } })).Total);
    }

    [SkippableFact]
    public async Task W03_300_Values_Are_Batched_With_Ordinals()
    {
        var content = await ContentAsync();
        var refs = Enumerable.Range(0, 300).Select(i => $"R{i:D3}").ToArray();
        ContentItem item = null!;
        var log = await CaptureAsync(async () => item = await SaveAsync(content, "BULK", refs: refs));
        var table = NewIndexTables().FirstOrDefault(t => Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(t)} WHERE {I("ItemId")} = @id", new { id = item.Id }) == 300);
        Assert.True(table != null, "没有带 Ordinal 的索引表存下 300 个值");
        Assert.Equal(Enumerable.Range(0, 300), Db.Ado.SqlQuery<int>($"SELECT {I("Ordinal")} FROM {I(table)} WHERE {I("ItemId")} = @id ORDER BY {I("Ordinal")}", new { id = item.Id }));
        var inserts = log.Count(l => Regex.IsMatch(l.Sql, $@"INSERT\s+INTO\s+\W?{table}\b", RegexOptions.IgnoreCase));
        Assert.True(inserts <= 3, $"300 个值用了 {inserts} 条 INSERT");
    }

    [SkippableFact]
    public async Task W04_Failure_On_First_Value_Write_Rolls_Back_Everything()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "W", f: "old");
        var json = DataJson(item.Id);
        var loaded = (await content.GetByIdAsync(item.Id))!;
        var etag = loaded.ETag;
        loaded.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "new"));
        // 裁定（2026-10-10）：在索引（值表或模型索引表）的第一次写入（INSERT/UPDATE/DELETE 都算）时注入失败，
        // 不依赖保存时先删后插还是按差异写。证明的不变：保存到一半失败，内容行和索引全部回滚。
        // SQL Server 差异写是 UPDATE alias SET ... FROM SYS_CONTENT_VALUE alias，不能只匹配 UPDATE 表名。
        // Oracle Updateable 会包成 Begin\nUPDATE ... End;，不能只看语句开头是不是 INSERT/UPDATE/DELETE。
        bool IsValueWrite(string sql)
        {
            var s = sql.TrimStart();
            if (!s.Contains(ValueTable, StringComparison.OrdinalIgnoreCase) && !s.Contains("SYS_CONTENT_IX_", StringComparison.OrdinalIgnoreCase)) return false;
            if (Regex.IsMatch(s, @"^\s*SELECT\b", RegexOptions.IgnoreCase)) return false;
            return Regex.IsMatch(s, @"\b(INSERT|UPDATE|DELETE|MERGE)\b", RegexOptions.IgnoreCase);
        }
        var injected = false;
        Db.Aop.OnLogExecuting = (sql, _) =>
        {
            if (!injected && IsValueWrite(sql)) { injected = true; throw new InjectedFaultException("注入失败"); }
        };
        await Assert.ThrowsAsync<InjectedFaultException>(() => content.UpdateAsync(loaded));
        Db.Aop.OnLogExecuting = null;
        Assert.True(injected, "保存没有写值表，故障没注入上");
        Assert.Equal(json, DataJson(item.Id));
        Assert.Equal(new[] { "old" }, TextIndex(item.Id));
        Assert.Equal(etag, (await content.GetByIdAsync(item.Id))!.ETag);

        // 外层事务回滚子用例
        var again = (await content.GetByIdAsync(item.Id))!;
        again.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "outer"));
        await using (var outer = await Services.GetRequiredService<IUnitOfWorkManager>().BeginScopeAsync(typeof(ContentItem)))
        {
            await content.UpdateAsync(again);
            // 不提交外层工作单元，释放时回滚所有嵌套写入。
        }
        Assert.Equal(json, DataJson(item.Id));
        Assert.Equal(new[] { "old" }, TextIndex(item.Id));
    }

    [SkippableFact]
    public async Task W05_Concurrent_Second_Writer_Gets_Conflict()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "W", f: "v0");
        var a = (await content.GetByIdAsync(item.Id))!;
        var b = (await content.GetByIdAsync(item.Id))!;
        a.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "A"));
        await content.UpdateAsync(a);
        b.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "B"));
        // ETag 不一致必须是明确的冲突错误，不是随便什么异常。
        await Assert.ThrowsAsync<OptimisticConcurrencyException>(() => content.UpdateAsync(b));
        Assert.Equal("A", JsonField(item.Id, "F")); // JSON 保留原大小写
        Assert.Equal(new[] { "a" }, TextIndex(item.Id)); // 索引文本统一小写
    }

    [SkippableFact]
    public async Task W06_Sequential_Writers_Both_Succeed()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "W", f: "v0");
        var a = (await content.GetByIdAsync(item.Id))!;
        var e0 = a.ETag;
        a.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "A"));
        await content.UpdateAsync(a);
        var b = (await content.GetByIdAsync(item.Id))!;
        var e1 = b.ETag;
        b.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "B"));
        await content.UpdateAsync(b);
        Assert.Equal("B", JsonField(item.Id, "F")); // JSON 保留原大小写
        Assert.Equal(new[] { "b" }, TextIndex(item.Id)); // 索引文本统一小写
        // 内容有变化的保存每次都产生新 ETag（不变的保存保持原 ETag，见 W01）。
        var e2 = (await content.GetByIdAsync(item.Id))!.ETag;
        Assert.False(string.IsNullOrEmpty(e2), "保存后 ETag 为空");
        Assert.NotEqual(e1, e2);
        Assert.NotEqual(e0, e1);
    }

    [SkippableFact]
    public async Task W07_Submit_Without_ETag_Does_Not_Silently_Overwrite()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "W", f: "v0");
        var stale = (await content.GetByIdAsync(item.Id))!;
        var other = (await content.GetByIdAsync(item.Id))!;
        other.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "other"));
        await content.UpdateAsync(other);
        var keptEtag = (await content.GetByIdAsync(item.Id))!.ETag;
        stale.ETag = null; // 网页提交没带 ETag
        stale.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "stale"));
        await Assert.ThrowsAsync<OptimisticConcurrencyException>(() => content.UpdateAsync(stale));
        Assert.Equal(new[] { "other" }, TextIndex(item.Id));
        Assert.Equal("other", JsonField(item.Id, "F"));
        Assert.Equal(keptEtag, (await content.GetByIdAsync(item.Id))!.ETag);
    }

    [SkippableFact]
    public async Task W08_Get_Prefers_Own_Scope_Over_Star()
    {
        var content = await ContentAsync();
        var g = await SaveAsync(content, "G1", f: "global");
        SetScope(g.Id, "X", "*");
        var own = await SaveAsync(content, "TMP", f: "own");
        Db.Ado.ExecuteCommand($"UPDATE {I("SYS_CONTENT_ITEM")} SET {I("Code")} = 'G1', {I("OrgId")} = 'X', {I("EnterpriseId")} = 'E' WHERE {I("Id")} = @id", new { id = own.Id });
        var got = await ContentAs("X", "E").GetAsync(Type, "G1");
        Assert.Equal("E", got!.EnterpriseId);
    }

    /// <summary>值表里某条内容的行：(FieldId, Ordinal) → (Id, 整行内容)。</summary>
    protected Dictionary<string, (long Id, string Row)> ValueRows(long itemId) =>
        Db.Ado.GetDataTable($"SELECT * FROM {I(ValueTable)} WHERE {I("ItemId")} = @id", new { id = itemId }).Rows.Cast<System.Data.DataRow>()
            .ToDictionary(r => Convert.ToString(r[P("FieldId")], System.Globalization.CultureInfo.InvariantCulture) + "#" + Convert.ToString(r[P("Ordinal")], System.Globalization.CultureInfo.InvariantCulture),
                r => (Convert.ToInt64(r[P("Id")]), string.Join("|", r.ItemArray.Select(Cell))));

    /// <summary>单元格转字符串：byte[]（MySQL varbinary 的 TextValue）按 UTF-8 解码，其余按不变区域格式化。</summary>
    protected static string? Cell(object? v) => v switch
    {
        byte[] bytes => System.Text.Encoding.UTF8.GetString(bytes),
        _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>
    /// W09（dr eggbot 裁决：保存时在一个事务里对比新旧值行，只写变了的）：只改单值字段 F，
    /// 写命令只能是内容行 1 条 UPDATE + 这条内容在模型索引表里的那一行；多值字段的值行一条不写，主键和内容都不变。
    /// </summary>
    [SkippableFact]
    public async Task W09_Edit_One_Field_Writes_Only_Item_And_Its_Index_Row()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "W", f: "old", n: 7, refs: new[] { "a", "b", "c" }, note: "keep");
        var before = ValueRows(item.Id);
        Assert.True(before.Count == 3, $"准备数据：值表只放多值字段 Refs 的 3 行，实际 {before.Count}");

        var loaded = (await content.GetByIdAsync(item.Id))!;
        loaded.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "new"));
        var log = await CaptureAsync(() => content.UpdateAsync(loaded));

        // Oracle Updateable 包成 Begin\nUPDATE ... End;，不能要求整段以 UPDATE 开头
        var writes = log.Where(l =>
        {
            var s = l.Sql.TrimStart();
            if (Regex.IsMatch(s, @"^\s*SELECT\b", RegexOptions.IgnoreCase)) return false;
            return Regex.IsMatch(s, @"\b(INSERT|DELETE|UPDATE|MERGE)\b", RegexOptions.IgnoreCase);
        }).Select(l => l.Sql).ToList();
        var itemWrites = writes.Where(w => w.Contains("SYS_CONTENT_ITEM", StringComparison.OrdinalIgnoreCase)).ToList();
        var valueWrites = writes.Where(w => w.Contains(ValueTable, StringComparison.OrdinalIgnoreCase)).ToList();
        var indexWrites = writes.Where(w => w.Contains("SYS_CONTENT_IX_", StringComparison.OrdinalIgnoreCase)).ToList();
        var dump = string.Join("\n---\n", writes);
        Assert.True(itemWrites.Count == 1, $"内容行应只写 1 次，实际 {itemWrites.Count}:\n{dump}");
        Assert.True(valueWrites.Count == 0, $"多值字段没变，值表不应有写命令，实际 {valueWrites.Count}:\n{dump}");
        Assert.True(indexWrites.Count == 1, $"模型索引表只原地更新这一行，实际 {indexWrites.Count}:\n{dump}");
        Assert.True(writes.Count == itemWrites.Count + indexWrites.Count, $"不应写别的表:\n{dump}");

        Assert.Equal(before, ValueRows(item.Id));
        // 不可筛选的字段不进索引（见 MapIndexTests）：Note 只留在 JSON 里，值表里没有它的行
        Assert.Equal("keep", JsonField(item.Id, "Note"));
        Assert.DoesNotContain("keep", TextIndex(item.Id));
        Assert.Equal(0, Db.Ado.GetInt($"SELECT COUNT(1) FROM {I(ValueTable)} WHERE {I("ItemId")} = @id AND {I("TextValue")} = 'keep'", new { id = item.Id }));
        Assert.Contains("new", TextIndex(item.Id));
    }

    /// <summary>
    /// W10：两个会话从同一个 ETag 出发，各改一个不同的字段。后保存的必须被 ETag 冲突拒绝，
    /// 不能因为字段不重叠就悄悄合并；库里只留第一个保存的结果。
    /// </summary>
    [SkippableFact]
    public async Task W10_Disjoint_Field_Edits_From_Same_ETag_Conflict_No_Silent_Merge()
    {
        await ContentAsync();
        var item = await SaveAsync(ContentAs("ORG1", "E1"), "W", f: "v0", n: 1);
        var a = (await ContentAs("ORG1", "E1").GetByIdAsync(item.Id))!;
        var sessionB = ContentAs("ORG1", "E1");
        var b = (await sessionB.GetByIdAsync(item.Id))!;
        Assert.Equal(a.ETag, b.ETag);
        var rowsBefore = ValueRows(item.Id);

        a.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "A"));
        await ContentAs("ORG1", "E1").UpdateAsync(a);
        var afterFirst = ValueRows(item.Id);
        var etagAfterFirst = Db.Ado.GetString($"SELECT {I("ETag")} FROM {I("SYS_CONTENT_ITEM")} WHERE {I("Id")} = @id", new { id = item.Id });

        b.Alter<ContentPart>(Type, p => p.Alter<NumericField>("N", n => n.Value = 2));
        await Assert.ThrowsAsync<OptimisticConcurrencyException>(() => sessionB.UpdateAsync(b));

        Assert.Equal("A", JsonField(item.Id, "F"));
        Assert.Equal(new[] { 1m }, NumberIndex(item.Id));
        Assert.Contains("a", TextIndex(item.Id));
        Assert.Equal(etagAfterFirst, Db.Ado.GetString($"SELECT {I("ETag")} FROM {I("SYS_CONTENT_ITEM")} WHERE {I("Id")} = @id", new { id = item.Id }));
        Assert.Equal(afterFirst.OrderBy(k => k.Key).Select(k => k.Key + "=" + k.Value.Row), ValueRows(item.Id).OrderBy(k => k.Key).Select(k => k.Key + "=" + k.Value.Row));
        Assert.Equal(rowsBefore.Count, afterFirst.Count);
    }

    // ───────────── 第 5 步：重建 ─────────────

    private object Rebuilder()
    {
        var type = FindType("IContentIndexRebuilder") ?? FindType("ContentIndexRebuilder");
        Assert.True(type != null, "没有内容索引重建命令（期望 IContentIndexRebuilder.RebuildAsync(string? contentType, int batchSize, CancellationToken)）");
        return Services.GetRequiredService(type!);
    }

    private async Task RebuildAsync(object rebuilder, int batchSize)
    {
        var m = rebuilder.GetType().GetMethod("RebuildAsync")!;
        await (Task)m.Invoke(rebuilder, new object?[] { Type, batchSize, CancellationToken.None })!;
    }

    private List<string> Snapshot() => AllIndexTables().SelectMany(t =>
            Db.Ado.GetDataTable($"SELECT * FROM {I(t)}").Rows.Cast<System.Data.DataRow>()
                .Select(r => t + "|" + string.Join("|", r.Table.Columns.Cast<System.Data.DataColumn>()
                    .Where(c => !c.ColumnName.Equals("Id", StringComparison.OrdinalIgnoreCase))
                    .Select(c => Cell(r[c])))))
        .OrderBy(s => s, StringComparer.Ordinal).ToList();

    private async Task<IContentManager> SeedRebuildAsync(int count)
    {
        var content = await ContentAsync();
        for (var i = 0; i < count; i++)
            await SaveAsync(content, $"R{i:D4}", f: $"t{i % 13}", n: i, refs: new[] { "a", "b" });
        return content;
    }

    private void ClearIndex() { foreach (var t in AllIndexTables()) Db.Ado.ExecuteCommand($"DELETE FROM {I(t)}"); }

    [SkippableFact]
    public async Task R01_Rebuild_Equals_Per_Item_Save()
    {
        await SeedRebuildAsync(1000);
        var expected = Snapshot();
        var rebuilder = Rebuilder();
        ClearIndex();
        await RebuildAsync(rebuilder, 100);
        Assert.Equal(expected, Snapshot());
    }

    [SkippableFact]
    public async Task R02_Rebuild_Twice_Is_Identical()
    {
        await SeedRebuildAsync(1000);
        var rebuilder = Rebuilder();
        await RebuildAsync(rebuilder, 100);
        var first = Snapshot();
        await RebuildAsync(rebuilder, 100);
        Assert.Equal(first, Snapshot());
    }

    [SkippableFact]
    public async Task R03_Rebuild_Resumes_From_Checkpoint()
    {
        await SeedRebuildAsync(1000);
        var expected = Snapshot();
        var rebuilder = Rebuilder();
        ClearIndex();
        var batches = 0;
        Db.Aop.OnLogExecuting = (sql, _) =>
        {
            if (sql.Contains("SYS_CONTENT_ITEM", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(sql, @"^\s*SELECT", RegexOptions.IgnoreCase) && ++batches == 4)
                throw new InjectedFaultException("第 4 批注入失败");
        };
        await Assert.ThrowsAsync<InjectedFaultException>(() => RebuildAsync(rebuilder, 100));
        Db.Aop.OnLogExecuting = null;
        await RebuildAsync(rebuilder, 100);
        Assert.Equal(expected, Snapshot());
    }

    [SkippableFact]
    public async Task R04_Rebuild_Repairs_Dirty_Rows_And_Truncates()
    {
        var content = await SeedRebuildAsync(20);
        var longText = string.Concat(Enumerable.Repeat("测", 401));
        var item = await SaveAsync(content, "LONG", f: longText);
        var expected = Snapshot();
        var rebuilder = Rebuilder();
        Db.Ado.ExecuteCommand($"UPDATE {I(ValueTable)} SET {I("TextValue")} = 'dirty'");
        foreach (var t in TypeIndexTables())
            foreach (var c in Columns(t).Select(c => c.DbColumnName).Where(c => char.ToUpperInvariant(c[0]) == 'T'))
                Db.Ado.ExecuteCommand($"UPDATE {I(t)} SET {I(c)} = 'dirty'");
        await RebuildAsync(rebuilder, 7);
        Assert.Equal(expected, Snapshot());
        Assert.Equal(string.Concat(Enumerable.Repeat("测", 400)), Assert.Single(TextIndex(item.Id)));
    }

    // ───────────── 工具 ─────────────

    private void DuplicateFirstRow(string table)
    {
        var cols = Columns(table).Where(c => !c.IsIdentity && !c.DbColumnName.Equals("Id", StringComparison.OrdinalIgnoreCase))
            .Select(c => c.DbColumnName).ToList();
        var list = string.Join(", ", cols.Select(I));
        var idCol = Columns(table).Any(c => c.DbColumnName.Equals("Id", StringComparison.OrdinalIgnoreCase) && !c.IsIdentity);
        var select = idCol ? $"(SELECT MAX({I("Id")}) + 1000000 FROM {I(table)}), {list}" : list;
        var insert = idCol ? $"{I("Id")}, {list}" : list;
        Db.Ado.ExecuteCommand($"INSERT INTO {I(table)} ({insert}) SELECT {select} FROM {I(table)} WHERE {I("Id")} = (SELECT MIN({I("Id")}) FROM {I(table)})");
    }

    protected static Type? FindType(string name) => AppDomain.CurrentDomain.GetAssemblies()
        .Where(a => a.GetName().Name?.StartsWith("ACL", StringComparison.Ordinal) == true)
        .SelectMany(a => { try { return a.GetTypes(); } catch (ReflectionTypeLoadException e) { return e.Types.OfType<Type>(); } })
        .FirstOrDefault(t => t.Name == name);

    /// <summary>测试注入的故障，用来断言事务回滚路径抛出的就是我们注入的那个异常。</summary>
    private sealed class InjectedFaultException : InvalidOperationException
    {
        public InjectedFaultException(string message) : base(message) { }
    }

    private sealed class ByteOrder : IComparer<byte[]>
    {
        public static readonly ByteOrder Instance = new();
        public int Compare(byte[]? x, byte[]? y) => ((ReadOnlySpan<byte>)x).SequenceCompareTo(y);
    }
}

public class ContentFunctionalTests_Sqlite() : ContentFunctionalCases(DbType.Sqlite);
public class ContentFunctionalTests_SqlServer() : ContentFunctionalCases(DbType.SqlServer);
public class ContentFunctionalTests_MySql() : ContentFunctionalCases(DbType.MySql);
public class ContentFunctionalTests_Postgres() : ContentFunctionalCases(DbType.PostgreSQL);
public class ContentFunctionalTests_Oracle() : ContentFunctionalCases(DbType.Oracle);

using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Content.Tests;

/// <summary>
/// 列表查询的执行计划（SQLite）：页和总数只查模型索引表，不整表扫；按字段排序顺着 (列, ItemId) 索引有序读，不另排序；
/// 筛选按 (列, ItemId) 索引定位。断言的是 EXPLAIN QUERY PLAN，不是耗时：一百万行的耗时见 WideFilterPerformanceTests（三个库）。
/// </summary>
public class ListQueryPlanTests : IDisposable
{
    private readonly ContentTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private sealed record Run(string Sql, string[] Plan);

    private static async Task<List<Run>> PlansAsync(ISqlSugarClient db, Func<Task> action)
    {
        var log = new List<(string Sql, SugarParameter[] Pars)>();
        db.Aop.OnLogExecuting = (sql, pars) => log.Add((sql, pars));
        await action();
        db.Aop.OnLogExecuting = null;
        return log
            .Where(l => l.Sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                        && l.Sql.Contains("SYS_CONTENT_IX_", StringComparison.OrdinalIgnoreCase))
            .Select(l => new Run(l.Sql, db.Ado.GetDataTable("EXPLAIN QUERY PLAN " + l.Sql, l.Pars)
                .Rows.Cast<System.Data.DataRow>().Select(r => r["detail"].ToString()!).ToArray()))
            .ToList();
    }

    private static async Task<IContentManager> SeedAsync(IServiceProvider sp)
    {
        var content = await SpeakerLab.OpenAsync(sp);
        var seen = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        for (var i = 0; i < 30; i++)
            await SpeakerLab.SaveAsync(content, $"K{i:D2}", 8000 + i % 5, i % 2 == 0 ? "车间01" : "车间02", i % 3 == 0, seen.AddDays(i), Array.Empty<string>());
        return content;
    }

    private static void AssertPageStaysOnIndex(Run run)
    {
        // 不允许先把全部匹配行物化（COUNT(*) OVER() 的样子）
        Assert.DoesNotContain(run.Plan, p => p.StartsWith("CO-ROUTINE", StringComparison.Ordinal));
        AssertNoTableScan(run);
    }

    /// <summary>索引表、值表都不整表扫（顺着索引扫是 SCAN … USING INDEX，可以）。</summary>
    private static void AssertNoTableScan(Run run)
        => Assert.DoesNotContain(run.Plan, p => System.Text.RegularExpressions.Regex.IsMatch(p, @"^SCAN SYS_CONTENT_\w+$"));

    /// <summary>
    /// 第一条是取页（严格：不整表扫、不另排序）；要总数时另有一条封顶的 COUNT。
    /// 总数带 LIMIT 10001，扫模型索引表也可以——代价有上限，不要求走某个字段索引。
    /// </summary>
    private static Run PageOf(List<Run> runs, bool includeTotal)
    {
        Assert.Equal(includeTotal ? 2 : 1, runs.Count);
        foreach (var count in runs.Skip(1))
            Assert.Contains(count.Plan, p => p.Contains("SYS_CONTENT_IX_", StringComparison.Ordinal));
        return runs[0];
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sort_By_Field_Reads_The_Column_Index_In_Order(bool includeTotal)
    {
        using var scope = _host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        Skip.IfNot(db.CurrentConnectionConfig.DbType == DbType.Sqlite, "计划断言只在 SQLite 上做");
        var content = await SeedAsync(scope.ServiceProvider);

        foreach (var sort in new[] { "Port", "Site", "Online", "Seen" })
        foreach (var descending in new[] { false, true })
        {
            var runs = await PlansAsync(db, () => content.ListPageAsync("Speaker",
                new ContentListQuery { Sort = sort, Descending = descending, Take = 10, IncludeTotal = includeTotal }));
            var page = PageOf(runs, includeTotal);
            AssertPageStaysOnIndex(page);
            Assert.Contains(page.Plan, p => System.Text.RegularExpressions.Regex.IsMatch(p, @"^(SCAN|SEARCH) SYS_CONTENT_IX_\d+ USING (COVERING )?INDEX IX_[TNBD]\d+"));
            Assert.DoesNotContain(page.Plan, p => p.Contains("TEMP B-TREE", StringComparison.Ordinal));
        }
    }

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Filters_Seek_The_Index_Table_Column(bool includeTotal)
    {
        using var scope = _host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        Skip.IfNot(db.CurrentConnectionConfig.DbType == DbType.Sqlite, "计划断言只在 SQLite 上做");
        var content = await SeedAsync(scope.ServiceProvider);
        var queries = new[]
        {
            new ContentListQuery { FilterField = "Site", FilterValue = "车间01" },
            new ContentListQuery { FilterField = "Port", FilterValue = "8001" },
            new ContentListQuery { FilterField = "Online", FilterValue = "true" },
            new ContentListQuery { FilterField = "Seen", FilterValue = "2024-01-05T03:04:05Z" },
            new ContentListQuery
            {
                Filters = new[]
                {
                    new ContentColumnFilter { Field = "Site", Values = new[] { "车间01", "车间02" } },
                    new ContentColumnFilter { Field = "Online", Values = new[] { "false" } }
                }
            },
            new ContentListQuery { FilterField = "Site", FilterValue = "车间01", Sort = "Port" }
        };
        foreach (var q in queries)
        {
            var runs = await PlansAsync(db, () => content.ListPageAsync("Speaker",
                new ContentListQuery { FilterField = q.FilterField, FilterValue = q.FilterValue, Filters = q.Filters, Sort = q.Sort, Take = 10, IncludeTotal = includeTotal }));
            var page = PageOf(runs, includeTotal);
            AssertPageStaysOnIndex(page);
            // 单值字段的条件按 (列, ItemId) 索引定位
            Assert.Contains(page.Plan, p => System.Text.RegularExpressions.Regex.IsMatch(p, @"^SEARCH SYS_CONTENT_IX_\d+ USING (COVERING )?INDEX IX_[TNBD]\d+ \([TNBD]\d+=\?"));
        }
    }

    /// <summary>
    /// 页和总数只查模型索引表，内容行随后按主键取（每个库都跑）。
    /// 连接内容表时，组织、软删条件落在内容表上，MySQL 估不准它们的选择性，会从内容表出发把整个组织排一遍。
    /// </summary>
    [Fact]
    public async Task Page_And_Count_Read_Only_The_Index_Table_Then_Items_By_Key()
    {
        using var scope = _host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var content = await SeedAsync(scope.ServiceProvider);
        await SpeakerLab.SaveAsync(content, "R0", 1, "车间01", true, DateTime.UtcNow, new[] { "K01" });
        var queries = new[]
        {
            new ContentListQuery { Take = 5 },
            new ContentListQuery { Take = 5, Sort = "Name", Descending = true },
            new ContentListQuery { Take = 5, Sort = "Port", Descending = true },
            new ContentListQuery { Take = 5, Code = "K1" },
            new ContentListQuery { Take = 5, Filters = new[] { new ContentColumnFilter { Field = "code", Values = new[] { "K01", "K02" } } } },
            new ContentListQuery { Take = 5, FilterField = "Site", FilterValue = "车间01", Sort = "Code" },
            new ContentListQuery { Take = 5, FilterField = "Refs", FilterValue = "K01" }
        };
        foreach (var q in queries)
        {
            var log = new List<string>();
            db.Aop.OnLogExecuting = (sql, _) => log.Add(sql);
            var page = await content.ListPageAsync("Speaker", q);
            db.Aop.OnLogExecuting = null;
            Assert.NotEmpty(page.Items);

            var list = log.Where(s => s.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                                      && s.Contains("SYS_CONTENT_IX_", StringComparison.OrdinalIgnoreCase)).ToList();
            Assert.Equal(2, list.Count);
            Assert.All(list, s => Assert.DoesNotContain("SYS_CONTENT_ITEM", s, StringComparison.OrdinalIgnoreCase));
            var items = Assert.Single(log, s => s.Contains("SYS_CONTENT_ITEM", StringComparison.OrdinalIgnoreCase));
            Assert.Matches(@"(?i)WHERE.*\bId\b.*\bIN\s*\(", items);
        }
    }

    /// <summary>没有值的行（字段缺失或空值）在有值的行之后，升序降序都是，彼此按 Code；分页跨过边界不丢不重。</summary>
    [Fact]
    public async Task Items_Without_The_Sort_Value_Come_Last_In_Both_Directions()
    {
        using var scope = _host.CreateScope();
        var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);
        var seen = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        await SpeakerLab.SaveAsync(content, "V1", 3, "b", true, seen, Array.Empty<string>());
        await SpeakerLab.SaveAsync(content, "V2", 1, "a", true, seen, Array.Empty<string>());
        await SpeakerLab.SaveAsync(content, "V3", 2, "c", true, seen, Array.Empty<string>());
        await SpeakerLab.SaveAsync(content, "E1", 5, "", true, seen, Array.Empty<string>()); // Site 空串：一行 TextValue NULL
        var missing = await content.NewAsync("Speaker");                                       // Port、Site 都缺：没有值行
        missing.Code = "M0";
        await content.CreateAsync(missing);

        async Task<string[]> Codes(string sort, bool desc, int skip, int take)
            => (await content.ListPageAsync("Speaker", new ContentListQuery { Sort = sort, Descending = desc, Skip = skip, Take = take }))
                .Items.Select(i => i.Code).ToArray();

        Assert.Equal(new[] { "V2", "V3", "V1", "E1", "M0" }, await Codes("Port", false, 0, 50));
        Assert.Equal(new[] { "E1", "V1", "V3", "V2", "M0" }, await Codes("Port", true, 0, 50));
        Assert.Equal(new[] { "V2", "V1", "V3", "E1", "M0" }, await Codes("Site", false, 0, 50));
        Assert.Equal(new[] { "V3", "V1", "V2", "E1", "M0" }, await Codes("Site", true, 0, 50));

        // 翻页：一页里一半有值一半没有；以及整页都在没有值的部分
        var paged = new List<string>();
        for (var p = 0; p < 3; p++) paged.AddRange(await Codes("Site", false, p * 2, 2));
        Assert.Equal(new[] { "V2", "V1", "V3", "E1", "M0" }, paged);
        var page = await content.ListPageAsync("Speaker", new ContentListQuery { Sort = "Site", Skip = 4, Take = 2 });
        Assert.Equal(new[] { "M0" }, page.Items.Select(i => i.Code).ToArray());
        Assert.Equal(5, page.Total);
        var beyond = await content.ListPageAsync("Speaker", new ContentListQuery { Sort = "Site", Skip = 10, Take = 2 });
        Assert.Empty(beyond.Items);
        Assert.Equal(5, beyond.Total);
    }
}

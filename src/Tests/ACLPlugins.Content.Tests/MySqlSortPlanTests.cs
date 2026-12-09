using System.Text.RegularExpressions;
using ACLPlugins.Content;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using ACL.SharedEntities;
using ACLPlugins.Core.Content;
using Xunit.Abstractions;

namespace ACLPlugins.Content.Tests;

/// <summary>
/// 验证 MySQL 按字段分页排序时通过 <c>(列, ItemId)</c> 索引有序读取至 Limit 即停，不建临时表、不对整个组织排序。
/// 通过 <c>EXPLAIN ANALYZE</c> 断言执行计划形状，并核对跨页及同值排序结果。
/// </summary>
public class MySqlSortPlanTests : IDisposable
{
    private readonly ContentTestHost _host = new();
    private readonly ITestOutputHelper _out;

    public MySqlSortPlanTests(ITestOutputHelper output) => _out = output;

    public void Dispose() => _host.Dispose();

    private static readonly DateTime Seen = new(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    [SkippableTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Sort_Page_Does_Not_Sort_The_Whole_Org(bool descending, bool includeTotal)
    {
        using var scope = _host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        Skip.IfNot(db.CurrentConnectionConfig.DbType == DbType.MySql, "MySQL 计划断言只在 MySQL 上做");
        var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);
        // 300 行时 MySQL 嫌值索引不划算、直接全表扫再排序；用 5000 行（批量写入）才是有意义的计划。不加索引提示。
        const int items = 5000, take = 10, skip = 20;
        await BulkSeedAsync(scope.ServiceProvider, items);

        foreach (var sort in new[] { "Port", "Site", "Seen" })
        {
            var log = new List<(string Sql, SugarParameter[] Pars)>();
            db.Aop.OnLogExecuting = (sql, pars) => log.Add((sql, pars));
            var page = await content.ListPageAsync("Speaker",
                new ContentListQuery { Sort = sort, Descending = descending, Skip = skip, Take = take, IncludeTotal = includeTotal });
            db.Aop.OnLogExecuting = null;
            Assert.Equal(take, page.Items.Count);
            // 查索引表的第一条是取页；要总数时另有一条封顶的 COUNT
            var run = log.First(l => l.Sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                                     && l.Sql.Contains("SYS_CONTENT_IX_", StringComparison.OrdinalIgnoreCase));
            var plan = string.Join("\n", db.Ado.GetDataTable("EXPLAIN ANALYZE " + run.Sql, run.Pars).Rows
                .Cast<System.Data.DataRow>().Select(r => r[0].ToString()));
            _out.WriteLine($"-- {sort} desc={descending} total={includeTotal}\n{run.Sql}\n{plan}");

            // 页查询按 ORDER BY 列, ItemId 顺着 (列, ItemId) 索引有序读，读够 Limit 就停。每个排序列 × 升/降序 × 是否要总数都断言。
            const int bound = 2 * (skip + take);
            var lines = plan.Split('\n');
            // Limit 下面第一条索引表扫描就是有序读：必须存在，且实际行数不超过 2×(skip+take)，不能扫全组织
            var limitAt = Array.FindIndex(lines, l => Regex.IsMatch(l, LimitPattern));
            Assert.True(limitAt >= 0, $"{sort}: 计划里没有 Limit\n{plan}");
            var scan = lines.Skip(limitAt + 1).FirstOrDefault(l => Regex.IsMatch(l, IndexScanPattern));
            Assert.True(scan != null, $"{sort}: Limit 下面不是模型索引表 IX_{{列}} 上的有序扫描\n{plan}");
            Assert.True(ActualRows(scan!) <= bound, $"{sort}: 页查询的索引扫描读了 {ActualRows(scan!)} 行（上限 {bound}，组织共 {items} 行）\n{scan}\n{plan}");
            // 不能有临时表/排序步骤，物化步骤也不超过上限
            var sortLines = lines.Where(l => Regex.IsMatch(l, NoSortPattern)).ToList();
            Assert.True(sortLines.Count == 0, $"{sort}: 页查询出现临时表或排序步骤\n{string.Join("\n", sortLines)}\n{plan}");
            foreach (var line in lines.Where(l => Regex.IsMatch(l, MaterializePattern)))
                Assert.True(ActualRows(line) <= bound, $"{sort}: 页查询物化了 {ActualRows(line)} 行（上限 {bound}）\n{line}\n{plan}");
        }
    }

    private const string LimitPattern = @"->\s*Limit(/Offset)?:";
    private const string IndexScanPattern = @"[Ii]ndex (range scan|scan|lookup) on SYS_CONTENT_IX_\d+ using IX_[NTD]\d+";
    private const string NoSortPattern = @"Temporary table|<temporary>|Sort row IDs|Sort: ";
    private const string MaterializePattern = @"Materialize|Temporary table|<temporary>";
    private const string ActualRowsPattern = @"actual time=[^)]*?rows=([0-9.]+)";

    private static double ActualRows(string line)
    {
        var m = Regex.Match(line, ActualRowsPattern);
        Assert.True(m.Success, $"计划行没有 actual rows：{line}");
        return double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>批量写 Speaker 内容行（同一组织 '*'，DataJson 带 Port/Site/Seen），按产品规则重建索引，再更新统计信息。</summary>
    private static async Task BulkSeedAsync(IServiceProvider services, int count)
    {
        var db = services.GetRequiredService<ISqlSugarClient>();
        var stamp = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var rows = new List<ContentItemRecord>(count);
        for (var i = 0; i < count; i++)
        {
            var seen = Seen.AddMinutes(i % 1009).ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
            rows.Add(new ContentItemRecord
            {
                Id = i + 1L, ETag = "1", CreatedAt = stamp, CreatedBy = "", UpdatedAt = stamp, UpdatedBy = "",
                IsDeleted = false, ContentType = "Speaker", Code = $"K{i:D5}", Name = $"K{i:D5}",
                OrgId = "*", EnterpriseId = "*",
                DataJson = $"{{\"Port\":{1000 + (i * 37) % 997},\"Site\":\"s{(i * 53) % 211}\",\"Seen\":\"{seen}\"}}"
            });
        }
        await db.Fastest<ContentItemRecord>().BulkCopyAsync(rows);
        await services.GetRequiredService<IContentIndexRebuilder>().RebuildAsync("Speaker", 5000);
        if (db.CurrentConnectionConfig.DbType == DbType.MySql)
        {
            var typeId = db.Queryable<ContentTypeRecord>().Where(t => t.Code == "Speaker").Select(t => t.Id).First();
            db.Ado.ExecuteCommand($"ANALYZE TABLE SYS_CONTENT_IX_{typeId}");
        }
    }

    /// <summary>同值很多、翻页跨过同值段：两次整次取出顺序相同，逐页拼起来等于整次取出，且 Id 不重不漏。同值不要求按 Code。每个库都跑。</summary>
    [Fact]
    public async Task Paging_Through_Ties_Matches_Full_Order()
    {
        using var scope = _host.CreateScope();
        var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);
        const int items = 40;
        for (var i = 0; i < items; i++)
            await SpeakerLab.SaveAsync(content, $"T{(i * 17) % items:D2}", i % 4, "g" + i % 3, i % 2 == 0, Seen.AddDays(i % 5), Array.Empty<string>());

        foreach (var sort in new[] { "Port", "Site", "Online", "Seen" })
        foreach (var descending in new[] { false, true })
        {
            var all = (await content.ListPageAsync("Speaker", new ContentListQuery { Sort = sort, Descending = descending, Take = 100 }))
                .Items.Select(i => i.Id).ToList();
            Assert.Equal(items, all.Count);
            var again = (await content.ListPageAsync("Speaker", new ContentListQuery { Sort = sort, Descending = descending, Take = 100 }))
                .Items.Select(i => i.Id).ToList();
            Assert.Equal(all, again);
            foreach (var size in new[] { 3, 7 })
            {
                var paged = new List<long>();
                for (var skip = 0; skip < items; skip += size)
                    paged.AddRange((await content.ListPageAsync("Speaker",
                        new ContentListQuery { Sort = sort, Descending = descending, Skip = skip, Take = size, IncludeTotal = skip % 2 == 0 }))
                        .Items.Select(i => i.Id));
                Assert.Equal(all, paged);
                Assert.Equal(items, paged.Distinct().Count());
            }
        }
    }
}

using ACLPlugins.Content.Fields;
using ACLPlugins.Core.Content;
using ACLPlugins.TestSupport;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Content.Tests;

/// <summary>
/// 排序翻页正确性（与实现方案无关）：逐页结果必须等于一次整次有序取出的切片。
/// 覆盖：两组织交替写入、NULL 排序值、降序、同值落在页边界、末页、深页。
/// 不断言边界裁剪 SQL 或策略注册；同值行不要求按 Code。
/// </summary>
public class SortPagingBoundaryTests
{
    private const string OrgA = "T1", OrgB = "T2", Ent = TestSession.DefaultEnterprise;
    private static readonly DateTime Seen = new(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private sealed record Row(string Code, string Org, decimal? Port, string? Site);

    /// <summary>A、B 两个组织交替写入；A 60 行、B 20 行；端口 7 档循环（大段同值），每 9 行一个空端口、每 11 行一个空车间。</summary>
    private static List<Row> Data()
    {
        var rows = new List<Row>();
        int a = 0, b = 0;
        for (var i = 0; i < 80; i++)
        {
            var isB = i % 4 == 3;
            var n = isB ? b++ : a++;
            var org = isB ? OrgB : OrgA;
            // 编码与写入顺序打乱，避免编码顺序恰好等于值顺序
            var code = $"{(isB ? "B" : "A")}{(n * 37) % 97:D2}";
            decimal? port = n % 9 == 4 ? null : n % 7;
            var site = n % 11 == 5 ? null : "s" + n % 3;
            rows.Add(new Row(code, org, port, site));
        }
        return rows;
    }

    private sealed class Lab : IDisposable
    {
        public readonly ContentTestHost Host;
        public Lab(List<Row> data)
        {
            Host = new ContentTestHost();
            // 每个组织只开一个会话作用域（一个库客户端），仍按原顺序 A/B 交替写入；不再每行一个连接
            var scopes = data.Select(r => r.Org).Distinct().ToDictionary(o => o, o => Host.Provider.CreateSessionScope(o, Ent));
            try
            {
                var managers = scopes.ToDictionary(kv => kv.Key, kv => SpeakerLab.OpenAsync(kv.Value.ServiceProvider).GetAwaiter().GetResult());
                foreach (var r in data)
                {
                    var content = managers[r.Org];
                    var item = content.NewAsync("Speaker").GetAwaiter().GetResult();
                    item.Code = r.Code;
                    item.Name = r.Code;
                    item.Alter<ContentPart>("Speaker", part =>
                    {
                        part.Alter<NumericField>("Port", f => f.Value = r.Port);
                        if (r.Site != null) part.Alter<TextField>("Site", f => f.Text = r.Site);
                        part.Alter<DateTimeField>("Seen", f => f.Value = Seen);
                    });
                    content.CreateAsync(item).GetAwaiter().GetResult();
                }
            }
            finally
            {
                foreach (var scope in scopes.Values) scope.Dispose();
            }
        }

        public async Task<(List<string> Codes, int Total)> PageAsync(string org, string sort, bool desc, int skip, int take)
        {
            using var scope = Host.Provider.CreateSessionScope(org, Ent);
            var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);
            var page = await content.ListPageAsync("Speaker",
                new ContentListQuery { Sort = sort, Descending = desc, Skip = skip, Take = take, IncludeTotal = true });
            return (page.Items.Select(i => i.Code).ToList(), page.Total);
        }

        public void Dispose() => Host.Dispose();
    }

    /// <summary>对每个 (org, sort, desc, take)：整次取出为基准，各 skip 的一页必须等于切片；拼接不重不漏；单调；只含本组织。</summary>
    private static async Task CheckAsync(string[] orgs, string[] sorts, bool[] descs, int take, Func<int, IEnumerable<int>>? extraSkips = null)
    {
        var data = Data();
        using var lab = new Lab(data);
        foreach (var org in orgs)
        foreach (var sort in sorts)
        foreach (var desc in descs)
        {
            var mine = data.Where(r => r.Org == org).ToDictionary(r => r.Code);
            var (all, total) = await lab.PageAsync(org, sort, desc, 0, ContentListQuery.MaxTake);
            Assert.Equal(mine.Count, total);
            Assert.Equal(mine.Keys.OrderBy(c => c), all.OrderBy(c => c)); // 只有本组织、一行不少
            AssertMonotonic(all.Select(c => Key(mine[c], sort)).ToList(), desc, $"{org}/{sort}/{desc}");

            // 稳定：再整次取一次，顺序必须相同
            var (again, _) = await lab.PageAsync(org, sort, desc, 0, ContentListQuery.MaxTake);
            Assert.Equal(all, again);

            var stitched = new List<string>();
            var skips = Enumerable.Range(0, (total + take - 1) / take + 1).Select(p => p * take).ToList();
            if (extraSkips != null) skips.AddRange(extraSkips(total));
            foreach (var skip in skips.Distinct())
            {
                var page = await lab.PageAsync(org, sort, desc, skip, take);
                Assert.Equal(total, page.Total);
                Assert.Equal(all.Skip(skip).Take(take), page.Codes);
                if (skip % take == 0 && skip < total) stitched.AddRange(page.Codes);
            }
            Assert.Equal(all, stitched); // 不重不漏
            Assert.Equal(stitched.Count, stitched.Distinct().Count());
        }
    }

    private static IComparable? Key(Row r, string sort) => sort == "Port" ? r.Port : r.Site;

    private static void AssertMonotonic(List<IComparable?> keys, bool desc, string label)
    {
        var firstNull = keys.FindIndex(k => k == null);
        if (firstNull >= 0) Assert.True(keys.Skip(firstNull).All(k => k == null), $"{label}: 空值的行应全在最后");
        var valued = keys.Take(firstNull < 0 ? keys.Count : firstNull).ToList();
        for (var i = 1; i < valued.Count; i++)
        {
            var c = Comparer<object>.Default.Compare(valued[i - 1], valued[i]);
            Assert.True(desc ? c >= 0 : c <= 0, $"{label}: 第 {i} 行顺序不对");
        }
    }

    // (1) 两个组织交替写入：页查询必须按组织过滤，否则小组织会被大组织带偏、漏行
    [SkippableFact]
    public Task TwoOrgs_Interleaved_PagesMatchFullOrder()
        => CheckAsync(new[] { OrgA, OrgB }, new[] { "Port", "Site" }, new[] { false, true }, 7);

    // (2) 空值（NULL）的行：排在有值的行之后，翻页与整次取出一致
    [SkippableFact]
    public Task NullSortValues_PagesMatchFullOrder()
        => CheckAsync(new[] { OrgA }, new[] { "Port", "Site" }, new[] { false }, 5,
            total => Enumerable.Range(total - 12, 12)); // 跨过“有值 → 空值”的那一页，逐个起点

    // (3) 降序
    [SkippableFact]
    public Task Descending_PagesMatchFullOrder()
        => CheckAsync(new[] { OrgA, OrgB }, new[] { "Port" }, new[] { true }, 6);

    // (4) 页边界正好落在同值段中间：每个起点都试一遍
    [SkippableFact]
    public Task DuplicateValues_OnPageBoundary_PagesMatchFullOrder()
        => CheckAsync(new[] { OrgA }, new[] { "Port" }, new[] { false, true }, 8,
            total => Enumerable.Range(1, total));

    // (5) 最后一页（不满一页）、正好翻过头
    [SkippableFact]
    public Task LastPage_PagesMatchFullOrder()
        => CheckAsync(new[] { OrgA, OrgB }, new[] { "Port", "Site" }, new[] { false, true }, 9,
            total => new[] { total - 1, total, total + 1 });

    // (6) 很深的页：skip 接近/远超总数
    [SkippableFact]
    public Task VeryDeepPage_PagesMatchFullOrder()
        => CheckAsync(new[] { OrgA, OrgB }, new[] { "Port" }, new[] { false, true }, 3,
            total => new[] { total - 3, total - 2, 1000, 100_000 });
}

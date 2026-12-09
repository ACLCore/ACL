using ACLPlugins.Tests;
using System.Reflection;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Content.Tests.MainReview;

/// <summary>
/// main 评审第 6 项：列头筛选取值没有上限（ContentIndexQuery.cs:64-70），Skip 也没有上限。
/// 入口必须拒绝：一列取值超过 500 个、或 Skip 大到离谱时抛 InvalidRequestException（HTTP 层映射为 400），
/// 不能把几千个参数或超深分页发给数据库。
/// </summary>
public class FilterValueLimitTests : IDisposable
{
    private readonly ContentTestHost _host = new();
    public void Dispose() => _host.Dispose();

    private static ContentListQuery PortFilter(int count, int skip = 0) => new()
    {
        Skip = skip,
        Filters = new[]
        {
            new ContentColumnFilter { Field = "Port", Values = Enumerable.Range(1, count).Select(i => i.ToString()).ToArray() }
        }
    };

    [Fact]
    public async Task Column_Filter_With_More_Than_500_Values_Is_Rejected_At_Entry()
    {
        using var scope = _host.CreateScope();
        var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);
        await SpeakerLab.SaveAsync(content, "A", 1, "车间01", online: true, DateTime.UtcNow, Array.Empty<string>());

        // 对照：500 个正好在上限内，正常返回
        var ok = await content.ListPageAsync("Speaker", PortFilter(500));
        Assert.Equal(1, ok.Total);

        Exception? error = null;
        try { await content.ListPageAsync("Speaker", PortFilter(501)); }
        catch (Exception ex) { error = ex; }
        Assert.True(error?.GetType().Name == "InvalidRequestException",
            $"列头筛选 501 个取值应在入口抛 InvalidRequestException（HTTP 400）；实际：{(error == null ? "正常执行了查询，没有拒绝" : error.GetType().Name + ": " + error.Message)}");
        BusinessThrowAssert.Is(error!, "InvalidRequestException", "INVALID_REQUEST");
    }

    [Fact]
    public async Task Skip_Is_Capped()
    {
        using var scope = _host.CreateScope();
        var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);

        foreach (var skip in new[] { 1_000_000, int.MaxValue })
        {
            Exception? error = null;
            try { await content.ListPageAsync("Speaker", new ContentListQuery { Skip = skip }); }
            catch (Exception ex) { error = ex; }
            Assert.True(error?.GetType().Name == "InvalidRequestException",
                $"Skip={skip} 超过上限应在入口抛 InvalidRequestException（HTTP 400）；实际：{(error == null ? "正常执行了查询，没有上限" : error.GetType().Name + ": " + error.Message)}");
            BusinessThrowAssert.Is(error!, "InvalidRequestException", "INVALID_REQUEST");
        }
    }

    // 裁定：不再限制所有列取值合计；改为每条实际执行的 SQL 参数不超过 ContentIndexQuery.MaxParametersPerStatement（2000）。
    private const int Budget = 2000;
    private const string Wide = "WideLab";

    private static async Task<(IContentManager content, string[] names)> WideAsync(IServiceProvider sp, int columns)
    {
        var defs = sp.GetRequiredService<IContentDefinitionManager>();
        var names = Enumerable.Range(1, columns).Select(i => "W" + i).ToArray();
        await defs.AlterPartDefinitionAsync(Wide, part =>
        {
            foreach (var n in names) part.WithField<TextField>(n, f => f.WithDisplayName(n).Filterable());
        });
        await defs.AlterTypeDefinitionAsync(Wide, t => t.DisplayedAs(Wide).Creatable().Listable().WithPart(Wide));
        var content = sp.GetRequiredService<IContentManager>();
        async Task Seed(string code, Func<string, string> value)
        {
            var item = await content.NewAsync(Wide);
            item.Code = code; item.Name = code;
            item.Alter<ContentPart>(Wide, part => { foreach (var n in names) part.Alter<TextField>(n, x => x.Text = value(n)); });
            await content.CreateAsync(item);
        }
        for (var i = 0; i < 2; i++) await Seed($"HIT{i}", n => "hit-" + n);
        foreach (var miss in names) await Seed("MISS-" + miss, n => n == miss ? "other" : "hit-" + n);
        return (content, names);
    }

    private static ContentListQuery WideQuery(string[] names, int perColumn) => WideQuery(names, names.Select(_ => perColumn).ToArray());

    private static ContentListQuery WideQuery(string[] names, int[] perColumn) => new()
    {
        Take = 100,
        Filters = names.Select((n, idx) => new ContentColumnFilter
        {
            Field = n,
            Values = Enumerable.Range(0, perColumn[idx] - 1).Select(i => $"{n}-dummy{i}").Append("hit-" + n).ToArray()
        }).ToArray()
    };

    private static async Task<(ContentItemPage? page, Exception? error, List<int> paramCounts)> RunCapturedAsync(
        IServiceProvider sp, IContentManager content, ContentListQuery query)
    {
        var db = sp.GetRequiredService<ISqlSugarClient>();
        var paramCounts = new List<int>();
        db.Aop.OnLogExecuting = (_, pars) => { lock (paramCounts) paramCounts.Add(pars?.Length ?? 0); };
        try { return (await content.ListPageAsync(Wide, query), null, paramCounts); }
        catch (Exception ex) { return (null, ex, paramCounts); }
        finally { db.Aop.OnLogExecuting = null; }
    }

    [Fact]
    public async Task Five_Columns_Of_500_Values_Exceed_Param_Budget_And_Are_Rejected_Without_Sql()
    {
        using var scope = _host.CreateScope();
        var (content, names) = await WideAsync(scope.ServiceProvider, 5);
        var (_, error, counts) = await RunCapturedAsync(scope.ServiceProvider, content, WideQuery(names, 500));
        Assert.True(error?.GetType().Name == "InvalidRequestException" && counts.Count == 0,
            $"5 列各 500 个取值（单条参数远超 {Budget}）应在拼 SQL 前抛 InvalidRequestException，且不执行任何 SQL；实际：" +
            $"{(error == null ? "没有拒绝" : error.GetType().Name + ": " + error.Message)}，执行了 {counts.Count} 条 SQL，单条最多 {(counts.Count == 0 ? 0 : counts.Max())} 个参数");
        BusinessThrowAssert.Is(error!, "InvalidRequestException", "INVALID_REQUEST");
    }

    /// <summary>每列 n 个值实测 n+1 个参数，另有 6 个固定参数：500+500+500+490 → 1503+491+6 = 2000。</summary>
    [Fact]
    public async Task At_Param_Budget_Is_Accepted_With_Every_Statement_Within_2000()
    {
        using var scope = _host.CreateScope();
        var (content, names) = await WideAsync(scope.ServiceProvider, 4);
        var (page, error, counts) = await RunCapturedAsync(scope.ServiceProvider, content, WideQuery(names, new[] { 500, 500, 500, 490 }));
        Assert.True(error == null, $"刚好卡在预算内应放行；实际：{error?.GetType().Name}: {error?.Message}");
        Assert.True(counts.Count > 0 && counts.All(c => c <= Budget) && counts.Max() > Budget - 50,
            $"每条 SQL 参数应 ≤ {Budget} 且接近预算；实际 [{string.Join(",", counts)}]");
        Assert.Equal(new[] { "HIT0", "HIT1" }, page!.Items.Select(i => i.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray());
        Assert.Equal(2, page.Total);
    }

    [Fact]
    public void MaxParametersPerStatement_Constant_Is_2000()
    {
        // 上限是 static readonly（插件单独编译，const 会被内联进插件），按运行时值比对
        var type = typeof(ACLPlugins.Core.Content.DefaultContentManager).Assembly.GetType("ACLPlugins.Core.Content.ContentIndexQuery");
        var f = type?.GetField("MaxParametersPerStatement", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        Assert.True(f is { IsStatic: true },
            $"ContentIndexQuery 上应有静态字段 MaxParametersPerStatement = 2000；实际：{(type == null ? "找不到 ContentIndexQuery" : "没有这个字段")}");
        Assert.Equal(Budget, (int)f!.GetValue(null)!);
    }
}

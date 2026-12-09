using ACLPlugins.Tests;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Content.Tests.MainReview;

/// <summary>
/// 深度审查：参数预算。只数取值不够——实际 SQL 还带组织、类型、分页等参数，32 列 × 63 个值会生成 2022 个参数。
/// 裁定：预算是 ContentIndexQuery.MaxParametersPerStatement = 2000，按每条实际执行的 SQL 计。
/// 先合并同一字段的重复筛选（取交集），再在拼 SQL 处校验实际参数数；超了按参数错误（InvalidRequestException）拒绝，不自动拆分，且一条 SQL 都不执行。
/// </summary>
public class FilterParamBudgetTests : IDisposable
{
    private readonly ContentTestHost _host = new();
    public void Dispose() => _host.Dispose();

    private const string Wide = "ParamBudgetLab";

    private static async Task<(IContentManager content, string[] names)> WideAsync(IServiceProvider sp, int columns)
    {
        var defs = sp.GetRequiredService<IContentDefinitionManager>();
        var names = Enumerable.Range(1, columns).Select(i => "P" + i).ToArray();
        await defs.AlterPartDefinitionAsync(Wide, part =>
        {
            foreach (var n in names) part.WithField<TextField>(n, f => f.WithDisplayName(n).Filterable());
        });
        await defs.AlterTypeDefinitionAsync(Wide, t => t.DisplayedAs(Wide).Creatable().Listable().WithPart(Wide));
        var content = sp.GetRequiredService<IContentManager>();
        foreach (var code in new[] { "HIT0", "HIT1" })
        {
            var item = await content.NewAsync(Wide);
            item.Code = code; item.Name = code;
            item.Alter<ContentPart>(Wide, part => { foreach (var n in names) part.Alter<TextField>(n, x => x.Text = "hit-" + n); });
            await content.CreateAsync(item);
        }
        return (content, names);
    }

    private static ContentColumnFilter Filter(string field, int count) => new()
    {
        Field = field,
        Values = Enumerable.Range(0, count - 1).Select(i => $"{field}-dummy{i}").Append("hit-" + field).ToArray()
    };

    [Fact]
    public async Task Max_Columns_Of_63_Values_Exceed_Param_Budget_And_Are_Rejected_Without_Sql()
    {
        using var scope = _host.CreateScope();
        var (content, names) = await WideAsync(scope.ServiceProvider, ContentListQuery.MaxFilterColumns);
        var query = new ContentListQuery { Take = 100, Filters = names.Select(n => Filter(n, 63)).ToArray() };

        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var paramCounts = new List<int>();
        db.Aop.OnLogExecuting = (_, pars) => { lock (paramCounts) paramCounts.Add(pars?.Length ?? 0); };
        Exception? error = null;
        try { await content.ListPageAsync(Wide, query); }
        catch (Exception ex) { error = ex; }
        finally { db.Aop.OnLogExecuting = null; }

        Assert.True(error?.GetType().Name == "InvalidRequestException" && paramCounts.Count == 0,
            $"32 列 × 63 个值（实际 2022 个参数，超过每条 2000 的预算）应在拼 SQL 前抛 InvalidRequestException，且不执行任何 SQL；" +
            $"期望：InvalidRequestException、0 条 SQL；实际：{(error == null ? "没有抛异常" : error.GetType().Name + ": " + error.Message)}，" +
            $"执行了 {paramCounts.Count} 条 SQL，单条最多 {(paramCounts.Count == 0 ? 0 : paramCounts.Max())} 个参数（预算 2000）");
        BusinessThrowAssert.Is(error!, "InvalidRequestException", "INVALID_REQUEST");
    }

    /// <summary>单字段 P1 的种子：每行 P1 取一个值，Code 与值相同。</summary>
    private static async Task<IContentManager> SingleFieldAsync(IServiceProvider sp, params string[] values)
    {
        var defs = sp.GetRequiredService<IContentDefinitionManager>();
        await defs.AlterPartDefinitionAsync(Wide, part => part.WithField<TextField>("P1", f => f.WithDisplayName("P1").Filterable()));
        await defs.AlterTypeDefinitionAsync(Wide, t => t.DisplayedAs(Wide).Creatable().Listable().WithPart(Wide));
        var content = sp.GetRequiredService<IContentManager>();
        foreach (var v in values)
        {
            var item = await content.NewAsync(Wide);
            item.Code = v; item.Name = v;
            item.Alter<ContentPart>(Wide, part => part.Alter<TextField>("P1", x => x.Text = v));
            await content.CreateAsync(item);
        }
        return content;
    }

    private static ContentColumnFilter In(string field, params string[] values) => new() { Field = field, Values = values };

    /// <summary>同一字段的两个筛选之间是「并且」：合并后取交集，不是并集。</summary>
    [Fact]
    public async Task Duplicate_Filters_On_Same_Field_Are_Intersected()
    {
        using var scope = _host.CreateScope();
        var content = await SingleFieldAsync(scope.ServiceProvider, "A", "B", "C", "D", "E");
        var page = await content.ListPageAsync(Wide, new ContentListQuery
        {
            Take = 100,
            Filters = new[] { In("P1", "A", "B", "C"), In("P1", "B", "C", "D") }
        });
        var codes = page.Items.Select(i => i.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray();
        Assert.True(codes.SequenceEqual(new[] { "B", "C" }) && page.Total == 2,
            $"同字段 {{A,B,C}} 与 {{B,C,D}} 应取交集 {{B,C}}、Total=2；实际 [{string.Join(",", codes)}]、Total={page.Total}");
    }

    [Fact]
    public async Task Duplicate_Filters_With_Empty_Intersection_Return_Empty_Page_Without_Sql()
    {
        using var scope = _host.CreateScope();
        var content = await SingleFieldAsync(scope.ServiceProvider, "A", "B", "C", "D");
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var paramCounts = new List<int>();
        db.Aop.OnLogExecuting = (_, pars) => { lock (paramCounts) paramCounts.Add(pars?.Length ?? 0); };
        ContentItemPage page;
        try
        {
            page = await content.ListPageAsync(Wide, new ContentListQuery
            {
                Take = 100,
                Filters = new[] { In("P1", "A", "B"), In("P1", "C", "D") }
            });
        }
        finally { db.Aop.OnLogExecuting = null; }
        Assert.Empty(page.Items);
        Assert.Equal(0, page.Total);
        Assert.All(paramCounts, n => Assert.True(n <= 2000, $"单条 SQL 参数数 {n} 超过 2000 预算"));
    }

    /// <summary>
    /// 正向：实际参数数刚好不超过 2000 的查询必须放行。单值字段筛在模型索引表的列上，每列只绑「值个数」个参数，
    /// 另有 4 个固定参数（会话的组织两个、企业两个）。列数受 MaxFilterColumns = 32 限制、每列值数受 MaxFilterValues = 500 限制，
    /// 这里用 4 列×499 值 = 4×499+4 = 2000 个参数。
    /// </summary>
    [Fact]
    public async Task Exactly_At_Param_Budget_Is_Accepted()
    {
        const int columns = 4, values = 499;
        using var scope = _host.CreateScope();
        var (content, names) = await WideAsync(scope.ServiceProvider, columns);
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var paramCounts = new List<int>();
        db.Aop.OnLogExecuting = (_, pars) => { lock (paramCounts) paramCounts.Add(pars?.Length ?? 0); };
        ContentItemPage page;
        try { page = await content.ListPageAsync(Wide, new ContentListQuery { Take = 100, Filters = names.Select(n => Filter(n, values)).ToArray() }); }
        finally { db.Aop.OnLogExecuting = null; }
        var max = paramCounts.Count == 0 ? 0 : paramCounts.Max();
        Assert.True(max is > 1950 and <= 2000, $"{columns} 列×{values} 值单条最多参数应在 (1950, 2000]，实际 {max}");
        Assert.Equal(columns * values + 4, max);
        Assert.True(paramCounts.All(c => c <= 2000), $"有语句超过 2000 个参数：[{string.Join(",", paramCounts)}]");
        Assert.Equal(new[] { "HIT0", "HIT1" }, page.Items.Select(i => i.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray());
        Assert.Equal(2, page.Total);
    }
}

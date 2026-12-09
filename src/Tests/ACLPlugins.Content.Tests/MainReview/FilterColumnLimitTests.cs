using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Content.Tests.MainReview;

/// <summary>
/// 入口列数上限 MaxFilterColumns = 32（与 MaxFilterValues = 500 同在 ContentListQuery）。
/// 规则：先合并同一字段的重复筛选，再数列；超过 32 列在入口按参数错误（ArgumentException 一族）拒绝，绝不静默截断。
/// </summary>
public class FilterColumnLimitTests : IDisposable
{
    private const int MaxFilterColumns = ContentListQuery.MaxFilterColumns;
    private const string Wide = "ColumnLimitLab";

    private readonly ContentTestHost _host = new();
    public void Dispose() => _host.Dispose();

    /// <summary>33 个可筛选字段 F1..F33。HIT 每列都是 hit-Fn；MISS 只有最后一个被筛选的列（F32）不同。</summary>
    private static async Task<(IContentManager content, string[] names)> SeedAsync(IServiceProvider sp)
    {
        var defs = sp.GetRequiredService<IContentDefinitionManager>();
        var names = Enumerable.Range(1, MaxFilterColumns + 1).Select(i => "F" + i).ToArray();
        await defs.AlterPartDefinitionAsync(Wide, part =>
        {
            foreach (var n in names) part.WithField<TextField>(n, f => f.WithDisplayName(n).Filterable());
        });
        await defs.AlterTypeDefinitionAsync(Wide, t => t.DisplayedAs(Wide).Creatable().Listable().WithPart(Wide));
        var content = sp.GetRequiredService<IContentManager>();
        foreach (var code in new[] { "HIT", "MISS" })
        {
            var item = await content.NewAsync(Wide);
            item.Code = code; item.Name = code;
            item.Alter<ContentPart>(Wide, part =>
            {
                foreach (var n in names)
                    part.Alter<TextField>(n, x => x.Text = code == "MISS" && n == "F32" ? "miss" : "hit-" + n);
            });
            await content.CreateAsync(item);
        }
        return (content, names);
    }

    private static ContentColumnFilter Hit(string field, params string[] extra) =>
        new() { Field = field, Values = extra.Append("hit-" + field).ToArray() };

    private static async Task<(string[]? Codes, Exception? Error)> RunAsync(IContentManager content, ContentColumnFilter[] filters)
    {
        try
        {
            var page = await content.ListPageAsync(Wide, new ContentListQuery { Take = 100, Filters = filters });
            return (page.Items.Select(i => i.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray(), null);
        }
        catch (Exception ex) { return (null, ex); }
    }

    [Fact]
    public async Task Exactly_32_Distinct_Columns_Are_Accepted_With_Correct_Results()
    {
        using var scope = _host.CreateScope();
        var (content, names) = await SeedAsync(scope.ServiceProvider);
        var (codes, error) = await RunAsync(content, names.Take(MaxFilterColumns).Select(n => Hit(n)).ToArray());

        Assert.Null(error);
        Assert.Equal(new[] { "HIT" }, codes);
    }

    [Fact]
    public async Task Thirty_Three_Distinct_Columns_Are_Rejected_With_Argument_Error()
    {
        using var scope = _host.CreateScope();
        var (content, names) = await SeedAsync(scope.ServiceProvider);
        var (codes, error) = await RunAsync(content, names.Select(n => Hit(n)).ToArray());

        AssertParameterError(error, $"33 个不同的筛选列应在入口按参数错误拒绝（上限 {MaxFilterColumns}），不能静默截断");
    }

    [Fact]
    public async Task Thirty_Three_Entries_Merging_To_32_Columns_Are_Accepted()
    {
        using var scope = _host.CreateScope();
        var (content, names) = await SeedAsync(scope.ServiceProvider);
        // F1..F32 各一条，再加一条重复的 F1（取值与第一条取交集后仍是 hit-F1）：33 条，合并后 32 列
        var filters = names.Take(MaxFilterColumns).Select(n => Hit(n))
            .Append(Hit("F1", "F1-other"))
            .ToArray();
        Assert.Equal(MaxFilterColumns + 1, filters.Length);

        var (codes, error) = await RunAsync(content, filters);

        Assert.Null(error);
        Assert.Equal(new[] { "HIT" }, codes);
    }

    /// <summary>MaxFilterColumns + 1 列（合并重复字段后），条目数更多：入口按参数错误拒绝（ArgumentException 一族，含 InvalidRequestException）。</summary>
    [Fact]
    public async Task Max_Plus_One_Columns_After_Merge_Are_Rejected_With_Parameter_Error()
    {
        using var scope = _host.CreateScope();
        var (content, names) = await SeedAsync(scope.ServiceProvider);
        var filters = names.Select(n => Hit(n)).Append(Hit(names[0], "dup-a")).Append(Hit(names[1], "dup-b")).ToArray();
        Assert.Equal(ContentListQuery.MaxFilterColumns + 3, filters.Length);
        var (_, error) = await RunAsync(content, filters);
        AssertParameterError(error, $"合并后 {ContentListQuery.MaxFilterColumns + 1} 列应按参数错误拒绝");
    }

    /// <summary>同上，拒绝发生在入口：调用期间不向数据库发任何内容查询。</summary>
    [Fact]
    public async Task Max_Plus_One_Columns_After_Merge_Are_Rejected_Before_Any_Query()
    {
        using var scope = _host.CreateScope();
        var (content, names) = await SeedAsync(scope.ServiceProvider);
        var filters = names.Select(n => Hit(n)).Append(Hit(names[0], "dup-a")).ToArray();
        var db = scope.ServiceProvider.GetRequiredService<SqlSugar.ISqlSugarClient>();
        var sql = new List<string>();
        db.Aop.OnLogExecuting = (text, _) => { if (text.Contains("SYS_CONTENT", StringComparison.OrdinalIgnoreCase)) sql.Add(text); };
        await RunAsync(content, filters);
        db.Aop.OnLogExecuting = null;
        Assert.True(sql.Count == 0, $"入口拒绝前已发出 {sql.Count} 条内容查询");
    }
    private static void AssertParameterError(Exception? error, string context)
    {
        Assert.True(error?.GetType().Name == "InvalidRequestException", $"{context}；实际：{(error == null ? "未抛异常" : error.GetType().Name + ": " + error.Message)}");
        Assert.Equal("INVALID_REQUEST", error!.GetType().GetProperty("Code")?.GetValue(error) as string);
    }

}

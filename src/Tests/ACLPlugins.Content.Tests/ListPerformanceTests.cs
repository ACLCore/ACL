using ACLPlugins.Content;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using Xunit.Abstractions;

namespace ACLPlugins.Content.Tests;

/// <summary>
/// 一百万行。稳定的断言是页大小、命中行和 SQL 形状。耗时上限只挡住退回全表扫描的情况。
/// 均值和分配见 ACLPlugins.Content.Benchmarks。
/// </summary>
public class ListPerformanceTests : IDisposable
{
    private const int TimeLimitMs = 10_000;

    private readonly ContentTestHost _host = new();
    private readonly ITestOutputHelper _output;

    public ListPerformanceTests(ITestOutputHelper output) => _output = output;

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Million_Rows_Page_And_Filter_Stay_On_The_Index()
    {
        using var scope = _host.CreateScope();
        var seedMs = await MillionRowLab.SeedAsync(scope.ServiceProvider);
        _output.WriteLine($"seed         rows={MillionRowLab.RowCount,-8} {seedMs} ms");

        var content = scope.ServiceProvider.GetRequiredService<IContentManager>();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var sql = new List<string>();
        db.Aop.OnLogExecuting = (text, _) => sql.Add(text);

        var pageMs = await Time(async () =>
        {
            var page = await content.ListPageAsync(MillionRowLab.TypeName, new ContentListQuery
            {
                Skip = 1_000,
                Take = 25,
                Sort = "Code"
            });
            Assert.Equal((ContentListQuery.MaxCountedTotal, true), (page.Total, page.TotalCapped));
            Assert.Equal(25, page.Items.Count);
            Assert.Equal(MillionRowLab.CodeFor(1_000), page.Items[0].Code);
            Assert.Equal(MillionRowLab.CodeFor(1_024), page.Items[^1].Code);
        });
        Report("page", 25, pageMs);

        sql.Clear();
        var deepMs = await Time(async () =>
        {
            var page = await content.ListPageAsync(MillionRowLab.TypeName, new ContentListQuery
            {
                Skip = 500_000,
                Take = 25,
                Sort = "Code"
            });
            Assert.Equal((ContentListQuery.MaxCountedTotal, true), (page.Total, page.TotalCapped));
            Assert.Equal(25, page.Items.Count);
            Assert.Equal(MillionRowLab.CodeFor(500_000), page.Items[0].Code);
            Assert.Equal(MillionRowLab.CodeFor(500_024), page.Items[^1].Code);
        });
        Report("deep-page", 25, deepMs);

        sql.Clear();
        var filterMs = await Time(async () =>
        {
            var filtered = await content.ListPageAsync(MillionRowLab.TypeName, new ContentListQuery
            {
                FilterField = "Port",
                FilterValue = "8000",
                Sort = "Port",
                Take = 25
            });
            Assert.Equal(MillionRowLab.RowCount / 1000, filtered.Total);
            Assert.Equal(25, filtered.Items.Count);
            Assert.Equal(MillionRowLab.CodeFor(0), filtered.Items[0].Code);
            Assert.Equal(MillionRowLab.CodeFor(24_000), filtered.Items[^1].Code);
        });
        Report("filter-sort", MillionRowLab.RowCount / 1000, filterMs);
        Assert.Contains(sql, text => text.Contains("SYS_CONTENT_IX_", StringComparison.OrdinalIgnoreCase));
        Assert.All(sql, text => Assert.DoesNotContain("json_extract", text, StringComparison.OrdinalIgnoreCase));
        Assert.All(sql, text => Assert.True(text.Length < 8_000, "筛选 SQL 长得像把全部 Id 拼进了 IN"));

        sql.Clear();
        var missMs = await Time(async () =>
        {
            var missed = await content.ListPageAsync(MillionRowLab.TypeName, new ContentListQuery
            {
                FilterField = "Note",
                FilterValue = "内部备注"
            });
            Assert.Equal(0, missed.Total);
            Assert.Empty(missed.Items);
        });
        Report("not-indexed", 0, missMs);
        Assert.DoesNotContain(sql, text => text.Contains("json_extract", StringComparison.OrdinalIgnoreCase));

        Assert.True(pageMs < TimeLimitMs, $"跳过 1000 行取一页用了 {pageMs} ms");
        Assert.True(deepMs < TimeLimitMs, $"跳过 50 万行取一页用了 {deepMs} ms");
        Assert.True(filterMs < TimeLimitMs, $"按端口筛选并排序用了 {filterMs} ms");
        Assert.True(missMs < TimeLimitMs, $"筛未建索引的列用了 {missMs} ms");
    }

    private void Report(string name, int rows, long milliseconds)
        => _output.WriteLine($"{name,-12} rows={rows,-8} {milliseconds} ms");

    private static async Task<long> Time(Func<Task> action)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await action();
        return watch.ElapsedMilliseconds;
    }
}

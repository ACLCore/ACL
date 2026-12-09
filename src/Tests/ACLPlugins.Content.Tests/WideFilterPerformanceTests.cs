using System.Diagnostics;
using System.Globalization;
using ACL.SharedEntities;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using ACLPlugins.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using Xunit.Abstractions;

namespace ACLPlugins.Content.Tests;

/// <summary>
/// 一百万行、32 个可筛选字段（文本、数值、布尔、时间；取值 2、10、100、1000 种）。ACL_TEST_MILLION=1 才跑。
/// 只灌内容行，索引由 <see cref="IContentIndexRebuilder"/> 按产品规则回填。每个查询都要在 2 秒内交回正确的页和总数。
/// 第 i 行字段 k 的取值是 i % 取值种数，所以全部字段都取 0 的行正好是 i % 1000 == 0 的一千行。
/// </summary>
public abstract class WideFilterPerformanceTests : MultiDbTestBase
{
    private const string Type = "Wide";
    private const int Fields = ContentListQuery.MaxFilterColumns;
    private static readonly int[] Kinds = { 2, 10, 100, 1000 };
    private static readonly DateTime Day0 = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    private readonly ITestOutputHelper _output;
    private ContentTestHost? _host;

    protected WideFilterPerformanceTests(DbType kind, ITestOutputHelper output) : base(kind) => _output = output;

    public override void Dispose()
    {
        _host?.Dispose();
        base.Dispose();
    }

    private static int Rows => int.TryParse(Environment.GetEnvironmentVariable("ACL_TEST_WIDE_ROWS"), out var rows) ? rows : 1_000_000;

    private static string Name(int k) => k switch
    {
        < 16 => $"T{k}",
        < 24 => $"N{k}",
        < 28 => $"B{k}",
        _ => $"D{k}"
    };

    private static int Kind(int k) => k is >= 24 and < 28 ? 2 : Kinds[k % Kinds.Length];

    private static string Filter(int k, int value) => Name(k)[0] switch
    {
        'T' => $"V{value}",
        'N' => value.ToString(CultureInfo.InvariantCulture),
        'B' => value == 0 ? "true" : "false",
        _ => Day0.AddDays(value).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
    };

    private static string Json(int i)
    {
        var parts = new string[Fields];
        for (var k = 0; k < Fields; k++)
        {
            var value = i % Kind(k);
            parts[k] = Name(k)[0] switch
            {
                'T' => $"\"{Name(k)}\":\"V{value}\"",
                'N' => $"\"{Name(k)}\":{value}",
                'B' => $"\"{Name(k)}\":{(value == 0 ? "true" : "false")}",
                _ => $"\"{Name(k)}\":\"{Day0.AddDays(value):yyyy-MM-dd'T'HH:mm:ss.fff'Z'}\""
            };
        }
        return "{" + string.Join(",", parts) + "}";
    }

    private static string Code(int i) => $"W{i:D7}";

    private async Task<IServiceScope> SeedAsync()
    {
        Skip.If(Environment.GetEnvironmentVariable("ACL_TEST_MILLION") != "1", "ACL_TEST_MILLION=1 才灌一百万行");
        _host = new ContentTestHost(ConnectionString, DbKind);
        var scope = _host.CreateScope();
        var sp = scope.ServiceProvider;
        await sp.GetRequiredService<IContentDefinitionManager>().AlterPartDefinitionAsync(Type, part =>
        {
            for (var k = 0; k < Fields; k++)
            {
                var name = Name(k);
                part = name[0] switch
                {
                    'T' => part.WithField<TextField>(name, f => f.Filterable()),
                    'N' => part.WithField<NumericField>(name, f => f.Filterable()),
                    'B' => part.WithField<BooleanField>(name, f => f.Filterable()),
                    _ => part.WithField<DateTimeField>(name, f => f.Filterable())
                };
            }
        });
        await sp.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(Type, t => t.Listable().WithPart(Type));

        var db = sp.GetRequiredService<ISqlSugarClient>();
        db.Ado.CommandTimeOut = 1800;
        if (DbKind == DbType.MySql) db.Ado.ExecuteCommand("SET GLOBAL local_infile = 1");
        var watch = Stopwatch.StartNew();
        var stamp = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        const int page = 50_000;
        for (var offset = 0; offset < Rows; offset += page)
        {
            var items = new List<ContentItemRecord>(page);
            for (var i = offset; i < offset + page && i < Rows; i++)
                items.Add(new ContentItemRecord
                {
                    Id = 1_000_000_000L + i, ETag = "1", CreatedAt = stamp, CreatedBy = "", UpdatedAt = stamp, UpdatedBy = "",
                    IsDeleted = false, ContentType = Type, Code = Code(i), Name = "w", OrgId = "*", EnterpriseId = "*", DataJson = Json(i)
                });
            await db.Fastest<ContentItemRecord>().PageSize(page).BulkCopyAsync(items);
        }
        _output.WriteLine($"{DbKind} items {watch.ElapsedMilliseconds} ms");
        watch.Restart();
        await sp.GetRequiredService<IContentIndexRebuilder>().RebuildAsync(Type, 20_000);
        _output.WriteLine($"{DbKind} index {watch.ElapsedMilliseconds} ms");
        return scope;
    }

    private async Task<ContentItemPage> TimedAsync(IServiceScope scope, string name, ContentListQuery query)
    {
        var content = scope.ServiceProvider.GetRequiredService<IContentManager>();
        var watch = Stopwatch.StartNew();
        var page = await content.ListPageAsync(Type, query);
        watch.Stop();
        _output.WriteLine($"{DbKind} {name,-24} {watch.ElapsedMilliseconds} ms total={page.Total} capped={page.TotalCapped}");
        Assert.True(watch.Elapsed < Limit, $"{DbKind} {name} 用了 {watch.ElapsedMilliseconds} ms");
        return page;
    }

    private static ContentColumnFilter[] AllZero(int columns)
        => Enumerable.Range(0, columns).Select(k => new ContentColumnFilter { Field = Name(k), Values = new[] { Filter(k, 0) } }).ToArray();

    [SkippableFact]
    public async Task Every_List_Query_On_A_Million_Rows_Answers_Within_Two_Seconds()
    {
        using var scope = await SeedAsync();
        var hits = Enumerable.Range(0, Rows).Where(i => i % 1000 == 0).Select(Code).ToList();

        foreach (var withTotal in new[] { true, false })
        {
            var all = await TimedAsync(scope, $"all-columns total={withTotal}",
                new ContentListQuery { Take = 25, IncludeTotal = withTotal, Filters = AllZero(Fields) });
            Assert.Equal(hits.Take(25), all.Items.Select(i => i.Code));
            Assert.Equal(withTotal ? hits.Count : -1, all.Total);
        }

        var flag = await TimedAsync(scope, "one-broad-flag", new ContentListQuery
        {
            Take = 25,
            Filters = new[] { new ContentColumnFilter { Field = Name(24), Values = new[] { Filter(24, 0) } } }
        });
        Assert.Equal((ContentListQuery.MaxCountedTotal, true), (flag.Total, flag.TotalCapped));
        Assert.Equal(Enumerable.Range(0, 25).Select(i => Code(i * 2)), flag.Items.Select(i => i.Code));

        var flagAndTen = await TimedAsync(scope, "flag-and-tenth", new ContentListQuery
        {
            Take = 25,
            Filters = new[]
            {
                new ContentColumnFilter { Field = Name(24), Values = new[] { Filter(24, 0) } },
                new ContentColumnFilter { Field = Name(17), Values = new[] { Filter(17, 0) } }
            }
        });
        Assert.Equal((ContentListQuery.MaxCountedTotal, true), (flagAndTen.Total, flagAndTen.TotalCapped));
        Assert.Equal(Enumerable.Range(0, 25).Select(i => Code(i * 10)), flagAndTen.Items.Select(i => i.Code));

        var none = await TimedAsync(scope, "no-match", new ContentListQuery
        {
            Filters = new[] { new ContentColumnFilter { Field = Name(3), Values = new[] { "V-1" } }, new ContentColumnFilter { Field = Name(1), Values = new[] { "V0" } } }
        });
        Assert.Equal((0, false), (none.Total, none.TotalCapped));
        Assert.Empty(none.Items);

        var sorted = await TimedAsync(scope, "sort-number-desc", new ContentListQuery { Take = 3, Sort = "N19", Descending = true });
        Assert.Equal(new[] { Code(Rows - 1), Code(Rows - 1001), Code(Rows - 2001) }, sorted.Items.Select(i => i.Code));
        Assert.Equal((ContentListQuery.MaxCountedTotal, true), (sorted.Total, sorted.TotalCapped));

        var sortedFiltered = await TimedAsync(scope, "filter-and-sort", new ContentListQuery
        {
            Take = 3,
            Sort = "D31",
            Filters = new[] { new ContentColumnFilter { Field = "T1", Values = new[] { "V0" } } }
        });
        Assert.Equal(new[] { Code(0), Code(1000), Code(2000) }, sortedFiltered.Items.Select(i => i.Code));

        // 多列相关宽筛放最后：MySQL 常把独立选择度乘错，物化大半表再按 Code 排序；别的查询先量完
        var broad = Enumerable.Range(0, Fields).Where(k => Kind(k) == 2).ToArray();
        var many = await TimedAsync(scope, "broad-columns", new ContentListQuery
        {
            Take = 25,
            Filters = broad.Select(k => new ContentColumnFilter { Field = Name(k), Values = new[] { Filter(k, 0) } }).ToArray()
        });
        Assert.Equal((ContentListQuery.MaxCountedTotal, true), (many.Total, many.TotalCapped));
        Assert.Equal(Enumerable.Range(0, 25).Select(i => Code(i * 2)), many.Items.Select(i => i.Code));
    }
}

public class WideFilterPerformanceTests_Sqlite(ITestOutputHelper output) : WideFilterPerformanceTests(DbType.Sqlite, output);
public class WideFilterPerformanceTests_MySql(ITestOutputHelper output) : WideFilterPerformanceTests(DbType.MySql, output);
public class WideFilterPerformanceTests_Postgres(ITestOutputHelper output) : WideFilterPerformanceTests(DbType.PostgreSQL, output);

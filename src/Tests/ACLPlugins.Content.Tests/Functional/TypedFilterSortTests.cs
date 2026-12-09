using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using Xunit;

namespace ACLPlugins.Content.Tests.Functional;

/// <summary>
/// 精确期望：多字段 AND（文本多值 + 布尔）、文本等值不做子串、日期按时刻筛选与排序。
/// 对照基准 S3/S8/S4 的查询形状；五个库同一结果。
/// </summary>
public abstract class TypedFilterSortCases(DbType kind) : ContentFunctionalTestsBase(kind)
{
    private const string Mes = "MesDoc";

    private async Task<IContentManager> MesAsync()
    {
        await ContentAsync();
        var definitions = Services.GetRequiredService<IContentDefinitionManager>();
        await definitions.AlterPartDefinitionAsync(Mes, part => part
            .WithField<TextField>("Status", f => f.Filterable())
            .WithField<TextField>("Line", f => f.Filterable())
            .WithField<BooleanField>("Urgent", f => f.Filterable())
            .WithField<DateTimeField>("PlannedAt", f => f.Filterable()));
        await definitions.AlterTypeDefinitionAsync(Mes, t => t.Creatable().Listable().WithPart(Mes));
        return ContentAs("X", null);
    }

    private static readonly DateTime Epoch = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static async Task SeedAsync(IContentManager content)
    {
        string[] statuses = { "合格", "不合格", "待检" };
        string[] lines = { "L06", "L07", "L08" };
        for (var i = 0; i < 36; i++)
        {
            var item = await content.NewAsync(Mes);
            item.Code = $"M{i:D2}"; item.Name = item.Code;
            var (s, l, u, d) = (statuses[i % 3], lines[i / 3 % 3], i % 2 == 0, Epoch.AddDays(i % 12).AddHours(i));
            item.Alter<ContentPart>(Mes, p =>
            {
                p.Alter<TextField>("Status", x => x.Text = s);
                p.Alter<TextField>("Line", x => x.Text = l);
                p.Alter<BooleanField>("Urgent", x => x.Value = u);
                p.Alter<DateTimeField>("PlannedAt", x => x.Value = d);
            });
            await content.CreateAsync(item);
        }
    }

    private static IEnumerable<int> All => Enumerable.Range(0, 36);

    private static async Task<string[]> Codes(IContentManager content, ContentListQuery q)
        => (await content.ListPageAsync(Mes, q)).Items.Select(i => i.Code).ToArray();

    [SkippableFact]
    public async Task Status_Line_Urgent_And_Matches_Exact_Expectation()
    {
        var content = await MesAsync();
        await SeedAsync(content);
        var expected = All.Where(i => i % 3 == 1 && (i / 3 % 3) is 1 or 2 && i % 2 != 0).Select(i => $"M{i:D2}").ToArray();
        var page = await content.ListPageAsync(Mes, new ContentListQuery
        {
            Take = 200,
            Filters = new[]
            {
                new ContentColumnFilter { Field = "Status", Values = new[] { "不合格" } },
                new ContentColumnFilter { Field = "Line", Values = new[] { "L07", "L08" } },
                new ContentColumnFilter { Field = "Urgent", Values = new[] { "false" } },
            }
        });
        Assert.Equal(expected, page.Items.Select(i => i.Code).ToArray());
        Assert.Equal(expected.Length, page.Total);
    }

    [SkippableFact]
    public async Task Text_Equality_Is_Not_Substring()
    {
        var content = await MesAsync();
        await SeedAsync(content);
        var page = await content.ListPageAsync(Mes, new ContentListQuery { FilterField = "Status", FilterValue = "合格", Take = 200 });
        Assert.Equal(All.Where(i => i % 3 == 0).Select(i => $"M{i:D2}").ToArray(), page.Items.Select(i => i.Code).ToArray());
        Assert.Equal(12, page.Total);
    }

    [SkippableFact]
    public async Task Date_Filter_And_Sort_Use_The_Instant()
    {
        var content = await MesAsync();
        await SeedAsync(content);
        DateTime At(int i) => Epoch.AddDays(i % 12).AddHours(i);

        // 同一时刻的不同写法都命中
        var target = At(5);
        foreach (var notation in new[] { target.ToString("yyyy-MM-ddTHH:mm:ssZ"), target.AddHours(8).ToString("yyyy-MM-ddTHH:mm:ss") + "+08:00" })
            Assert.Equal(new[] { "M05" }, await Codes(content, new ContentListQuery { FilterField = "PlannedAt", FilterValue = notation }));

        var asc = All.OrderBy(At).ThenBy(i => $"M{i:D2}", StringComparer.Ordinal).Select(i => $"M{i:D2}").ToArray();
        Assert.Equal(asc, await Codes(content, new ContentListQuery { Sort = "PlannedAt", Take = 200 }));
        var desc = All.OrderByDescending(At).ThenBy(i => $"M{i:D2}", StringComparer.Ordinal).Select(i => $"M{i:D2}").ToArray();
        Assert.Equal(desc, await Codes(content, new ContentListQuery { Sort = "PlannedAt", Descending = true, Take = 200 }));
    }
}

public class TypedFilterSortTests_Sqlite() : TypedFilterSortCases(DbType.Sqlite);
public class TypedFilterSortTests_SqlServer() : TypedFilterSortCases(DbType.SqlServer);
public class TypedFilterSortTests_MySql() : TypedFilterSortCases(DbType.MySql);
public class TypedFilterSortTests_PostgreSql() : TypedFilterSortCases(DbType.PostgreSQL);
public class TypedFilterSortTests_Oracle() : TypedFilterSortCases(DbType.Oracle);

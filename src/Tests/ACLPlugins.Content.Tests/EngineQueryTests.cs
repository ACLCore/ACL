using System.Text.RegularExpressions;
using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Core.Content;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Content.Tests;

/// <summary>
/// 同一套筛选、布尔排序、时间回填，在能连上的库上各跑一遍。
/// 和其他多库用例一样按 ACL_TEST_DB（可逗号分隔）选库，SQLite 总是跑；CONTENT_REQUIRE_ENGINES=1 时五个库都必须在。
/// </summary>
public class EngineQueryTests
{
    public static IEnumerable<object[]> Engines()
    {
        if (ContentEngine.RequireEngines)
        {
            foreach (var name in ContentEngine.Names)
                yield return new object[] { name };
            yield break;
        }

        foreach (var name in ContentEngine.Names)
        {
            if (ContentEngine.IsEnabled(name))
                yield return new object[] { name };
        }
    }

    [Theory]
    [MemberData(nameof(Engines))]
    public async Task Filter_Boolean_Sort_And_Date_Run_On_The_Engine(string engine)
    {
        using var lab = ContentEngine.Open(engine);
        using var scope = lab.Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();

        var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);
        var early = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var later = new DateTime(2024, 6, 7, 8, 9, 10, DateTimeKind.Utc);
        await SpeakerLab.SaveAsync(content, "B", 9000, "车间01", online: false, early, Array.Empty<string>());
        await SpeakerLab.SaveAsync(content, "A", 8000, "车间01", online: true, later, new[] { "X" });
        await SpeakerLab.SaveAsync(content, "C", 8500, "车间02", online: true, later, Array.Empty<string>());

        var both = await content.ListPageAsync("Speaker", new ContentListQuery
        {
            Filters = new[]
            {
                new ContentColumnFilter { Field = "Port", Values = new[] { "8000", "8500" } },
                new ContentColumnFilter { Field = "site", Values = new[] { "车间01" } }
            }
        });
        Assert.Equal("A", Assert.Single(both.Items).Code);

        var sql = new List<string>();
        db.Aop.OnLogExecuting = (text, _) => sql.Add(text);
        var byFlag = await content.ListPageAsync("Speaker", new ContentListQuery { Sort = "Online" });
        Assert.Equal(new[] { "B", "A", "C" }, byFlag.Items.Select(item => item.Code).ToArray());
        Assert.Contains(sql, text => text.Contains("SYS_CONTENT_IX_", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(sql, text =>
            text.Contains("json_extract", StringComparison.OrdinalIgnoreCase)
            || text.Contains("JSON_VALUE", StringComparison.OrdinalIgnoreCase)
            || text.Contains("JSON_EXTRACT", StringComparison.OrdinalIgnoreCase));
        if (engine == ContentEngine.SqlServer)
        {
            Assert.Contains(sql, text => Regex.IsMatch(
                text,
                @"ORDER\s+BY\s+\[B\d+\]",
                RegexOptions.IgnoreCase));
        }

        var byTime = await content.ListPageAsync("Speaker", new ContentListQuery
        {
            FilterField = "Seen",
            FilterValue = later.ToString("o")
        });
        Assert.Equal(new[] { "A", "C" }, byTime.Items.Select(item => item.Code).OrderBy(code => code).ToArray());
    }
}

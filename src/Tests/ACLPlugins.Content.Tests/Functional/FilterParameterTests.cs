using ACLPlugins.Content;
using SqlSugar;
using Xunit;

namespace ACLPlugins.Content.Tests.Functional;

/// <summary>筛选值必须作为参数绑定，SQL 文本里不出现值本身（防注入；同形状同 SQL）。</summary>
public abstract class FilterParameterCases(DbType kind) : ContentFunctionalTestsBase(kind)
{
    [SkippableTheory]
    [InlineData("o'brien")]
    [InlineData("' OR '1'='1")]
    public async Task Filter_Value_With_Quote_Is_Bound_As_Parameter(string value)
    {
        var content = await ContentAsync();
        await SaveAsync(content, "HIT", f: value);
        await SaveAsync(content, "MISS", f: "other");

        foreach (var query in new[]
        {
            new ContentListQuery { FilterField = "F", FilterValue = value },
            new ContentListQuery { Filters = new[] { new ContentColumnFilter { Field = "F", Values = new[] { value, "zzz" } } } },
            new ContentListQuery { Filters = new[] { new ContentColumnFilter { Field = "code", Values = new[] { value, "HIT" } } }, Sort = "F" },
        })
        {
            ContentItemPage page = null!;
            var log = await CaptureAsync(async () => page = await content.ListPageAsync(Type, query));
            Assert.Equal(new[] { "HIT" }, page.Items.Select(i => i.Code).ToArray());
            Assert.Equal(1, page.Total);
            Assert.All(log, l =>
            {
                Assert.DoesNotContain(value, l.Sql, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("'zzz'", l.Sql);
                Assert.DoesNotContain("'HIT'", l.Sql);
            });
        }

        // 注入串当筛选值只匹配它自己，不会变成“全部”
        var none = await content.ListPageAsync(Type, new ContentListQuery { FilterField = "F", FilterValue = "x' OR '1'='1" });
        Assert.Equal(0, none.Total);
    }
}

public class FilterParameterTests_Sqlite() : FilterParameterCases(DbType.Sqlite);
public class FilterParameterTests_SqlServer() : FilterParameterCases(DbType.SqlServer);
public class FilterParameterTests_MySql() : FilterParameterCases(DbType.MySql);
public class FilterParameterTests_PostgreSql() : FilterParameterCases(DbType.PostgreSQL);
public class FilterParameterTests_Oracle() : FilterParameterCases(DbType.Oracle);

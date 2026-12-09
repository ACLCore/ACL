using ACLPlugins.Content.Metadata;
using System.Text.RegularExpressions;
using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Core.Content;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Content.Tests;

/// <summary>查询打在 Map 索引上：与、或、排序、分页，以及时间字面量。</summary>
public class IndexQueryTests : IDisposable
{
    private readonly ContentTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Filter_Sort_And_Page_Use_The_Index()
    {
        using var scope = _host.CreateScope();
        var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);
        var early = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var later = new DateTime(2024, 6, 7, 8, 9, 10, DateTimeKind.Utc);
        await SpeakerLab.SaveAsync(content, "B", 9000, "车间01", online: false, early, Array.Empty<string>());
        await SpeakerLab.SaveAsync(content, "A", 8000, "车间01", online: true, later, new[] { "X", "Y" });
        await SpeakerLab.SaveAsync(content, "C", 8500, "车间02", online: true, later, new[] { "Z" });

        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var sql = new List<string>();
        db.Aop.OnLogExecuting = (text, _) => sql.Add(text);

        var both = await content.ListPageAsync("Speaker", new ContentListQuery
        {
            Filters = new[]
            {
                new ContentColumnFilter { Field = "Port", Values = new[] { "8000", "8500" } },
                new ContentColumnFilter { Field = "site", Values = new[] { "车间01" } }
            }
        });
        Assert.Equal("A", Assert.Single(both.Items).Code);

        var byPort = await content.ListPageAsync("Speaker", new ContentListQuery
        {
            FilterField = "Site",
            FilterValue = "车间01",
            Sort = "Port",
            Descending = true
        });
        Assert.Equal(new[] { "B", "A" }, byPort.Items.Select(item => item.Code).ToArray());

        var byFlag = await content.ListPageAsync("Speaker", new ContentListQuery { Sort = "Online" });
        Assert.Equal(new[] { "B", "A", "C" }, byFlag.Items.Select(item => item.Code).ToArray());

        var byTime = await content.ListPageAsync("Speaker", new ContentListQuery
        {
            FilterField = "Seen",
            FilterValue = later.ToString("o"),
            Sort = "Seen"
        });
        Assert.Equal(new[] { "A", "C" }, byTime.Items.Select(item => item.Code).ToArray());

        var note = await content.ListPageAsync("Speaker", new ContentListQuery { FilterField = "Note", FilterValue = "内部备注" });
        Assert.Equal(0, note.Total);

        var picked = await content.ListPageAsync("Speaker", new ContentListQuery { FilterField = "Refs", FilterValue = "X" });
        Assert.Equal(1, picked.Total);
        Assert.Equal("A", Assert.Single(picked.Items).Code);

            Assert.Contains(sql, text =>
                text.Contains("SYS_CONTENT_VALUE", StringComparison.OrdinalIgnoreCase)
                && text.Contains(" IN ", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(sql, text => text.Contains("json_extract", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Page_Does_Not_Return_The_Whole_Type()
    {
        using var scope = _host.CreateScope();
        var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);
        var seen = new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 30; i++)
            await SpeakerLab.SaveAsync(content, $"S{i:D2}", 8000 + (i % 3), "车间01", i % 2 == 0, seen, Array.Empty<string>());

        var page = await content.ListPageAsync("Speaker", new ContentListQuery { Skip = 10, Take = 10, Sort = "Code" });
        Assert.Equal(30, page.Total);
        Assert.Equal(10, page.Items.Count);
        Assert.Equal("S10", page.Items[0].Code);
        Assert.Equal("S19", page.Items[^1].Code);

        var filtered = await content.ListPageAsync("Speaker", new ContentListQuery
        {
            FilterField = "Port",
            FilterValue = "8000",
            Sort = "Code",
            Take = 5
        });
        Assert.Equal(10, filtered.Total);
        Assert.Equal(5, filtered.Items.Count);
        Assert.All(filtered.Items, item => Assert.Equal(0, int.Parse(item.Code[1..]) % 3));
    }

    [Fact]
    public void Boolean_Sort_Casts_Bit_Before_Min()
    {
        using var db = new SqlSugarClient(new SqlSugar.ConnectionConfig
        {
            DbType = DbType.SqlServer,
            ConnectionString = "Server=127.0.0.1;Database=none;User ID=x;Password=x;Connect Timeout=1",
            IsAutoCloseConnection = true,
            ConfigureExternalServices = new ConfigureExternalServices
            {
                EntityService = (property, column) => SqlSugarEntityMapping.ConfigureColumn(property, column, DbType.SqlServer),
                EntityNameService = (type, entity) => SqlSugarEntityMapping.ConfigureTable(type, entity, DbType.SqlServer)
            }
        });

        // FieldId 和生产代码一样取自字段定义（SYS_CONTENT_FIELD.Id 随定义加载），不写死
        var flagField = new ContentPartFieldDefinition(new ContentFieldDefinition("BooleanField"), "Flag", null)
        {
            Id = new ACLPlugins.Data.SnowflakeIdGenerator().NextId()
        };
        var fieldId = flagField.Id!.Value;
        var sql = db.Queryable<ContentItemRecord>()
            .OrderBy(r => SqlFunc.Subqueryable<ContentValueRecord>()
                .Where(v => v.ItemId == r.Id && v.ContentType == r.ContentType && v.FieldId == fieldId)
                .Min(v => SqlFunc.ToInt32(v.Flag)))
            .ToSql().Key;

        Assert.Matches(
            new Regex(@"MIN\s*\(\s*CAST\s*\(\s*\[Flag\]\s+AS\s+INT\s*\)\s*\)", RegexOptions.IgnoreCase),
            sql);
        Assert.DoesNotMatch(new Regex(@"MIN\s*\(\s*\[?Flag\]?\s*\)", RegexOptions.IgnoreCase), sql);
    }
}

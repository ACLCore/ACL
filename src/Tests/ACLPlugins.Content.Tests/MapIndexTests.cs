using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Core.Content;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Content.Tests;

/// <summary>Map：保存时把可筛选列投影成索引（单值进模型索引表一列，多值拆成值行），不把 JSON 拿来当查询列。</summary>
public class MapIndexTests : IDisposable
{
    private readonly ContentTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Save_Projects_Filterable_Fields_And_Splits_Picker_Values()
    {
        using var scope = _host.CreateScope();
        var content = await SpeakerLab.OpenAsync(scope.ServiceProvider);
        var seen = new DateTime(2024, 6, 7, 8, 9, 10, DateTimeKind.Utc);
        await SpeakerLab.SaveAsync(content, "A", 8000, "车间01", online: true, seen, new[] { "X", "Y" }, note: "不进索引");

        var db = scope.ServiceProvider.GetRequiredService<SqlSugar.ISqlSugarClient>();
        var item = db.Queryable<ContentItemRecord>().Where(r => r.ContentType == "Speaker" && r.Code == "A").First();
        var fields = db.Queryable<ContentFieldRecord>().Where(f => f.TypeCode == "Speaker").ToList().ToDictionary(f => f.Code, f => f.Id);
        var typeId = db.Queryable<ContentTypeRecord>().Where(t => t.Code == "Speaker").Select(t => t.Id).First();
        var dialect = ACLPlugins.Data.Dialects.SqlDialectFactory.Of(db);
        var row = db.Ado.GetDataTable($"SELECT * FROM {dialect.Identifier($"SYS_CONTENT_IX_{typeId}")} WHERE {dialect.Identifier("ItemId")} = @id", new { id = item.Id }).Rows.Cast<System.Data.DataRow>().Single();
        var columns = row.Table.Columns.Cast<System.Data.DataColumn>().Select(c => c.ColumnName).ToList();

        Assert.DoesNotContain(columns, c => c.EndsWith(fields["Note"].ToString(), StringComparison.Ordinal));
        Assert.DoesNotContain(columns, c => c.EndsWith(fields["Refs"].ToString(), StringComparison.Ordinal));
        Assert.Equal(8000m, Convert.ToDecimal(row["N" + fields["Port"]]));
        Assert.Equal("车间01", row["T" + fields["Site"]] is byte[] bytes ? System.Text.Encoding.UTF8.GetString(bytes) : row["T" + fields["Site"]]);
        Assert.True(Convert.ToBoolean(row["B" + fields["Online"]]));
        // 日期存成 UTC 毫秒
        var at = row["D" + fields["Seen"]];
        Assert.Equal(seen, at is string text ? DateTime.SpecifyKind(DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture), DateTimeKind.Utc) : DateTime.SpecifyKind((DateTime)at, DateTimeKind.Utc));

        // 值表只放多值字段：文本索引存小写，按 Ordinal 0、1 排开
        var values = db.Queryable<ContentValueRecord>().Where(v => v.ItemId == item.Id).ToList();
        Assert.All(values, v => Assert.Equal(fields["Refs"], v.FieldId));
        Assert.Equal(new[] { "x", "y" }, values.OrderBy(v => v.Ordinal).Select(v => v.TextValue).ToArray());
    }

    /// <summary>一张索引表的列数有上限（MySQL 行长、InnoDB 索引个数）：到上限可以保存，多一个在保存定义时就拒绝，库里的定义不动。</summary>
    [Fact]
    public async Task Filterable_Single_Value_Fields_Per_Model_Are_Capped()
    {
        using var scope = _host.CreateScope();
        var definitions = scope.ServiceProvider.GetRequiredService<IContentDefinitionManager>();
        await definitions.AlterPartDefinitionAsync("CapModel", part =>
        {
            for (var i = 0; i < ACLPlugins.Content.Settings.ContentPartFieldSettings.MaxFilterableSingleValueFields; i++) part.WithField<TextField>("F" + i, f => f.Filterable());
        });
        await definitions.AlterTypeDefinitionAsync("CapModel", t => t.Listable().WithPart("CapModel"));

        var error = await Assert.ThrowsAsync<ACLPlugins.Abstractions.Routing.InvalidRequestException>(() =>
            definitions.AlterPartDefinitionAsync("CapModel", part => part.WithField<TextField>("Extra", f => f.Filterable())));
        Assert.Contains(ACLPlugins.Content.Settings.ContentPartFieldSettings.MaxFilterableSingleValueFields.ToString(), error.Message);
        var stored = await definitions.RefreshTypeDefinitionAsync("CapModel");
        Assert.DoesNotContain(stored!.Parts.SelectMany(p => p.PartDefinition.Fields), f => f.Name == "Extra");
    }
}

using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.DataSources;
using SqlSugar;

namespace ACLPlugins.Core.Foundation.Unit.Services;

[DataSource("MeasureUnit")]
public sealed class MeasureUnitDataSource : DataSource<MeasureUnitOption>
{
    public override string Title => "选择计量单位";
    public override string ValueField => nameof(MeasureUnitOption.Code);
    public override string DisplayField => nameof(MeasureUnitOption.Name);
    protected override void BuildSearchFields(ACLPlugins.UI.Definition.ClientMetaModel.QueryFields<MeasureUnitOption> query)
    {
        query.BindProperty(row=>row.Code).Header("编码").SearchLike().EnableSearchOnEnter();
        query.BindProperty(row=>row.Name).Header("名称").SearchLike().EnableSearchOnEnter();
    }
    protected override void BuildColumns(DataSourceColumns<MeasureUnitOption> columns)
    {
        columns.Add(row => row.Code).Header("单位编码").Width(120);
        columns.Add(row => row.Name).Header("单位名称");
        columns.Add(row => row.Symbol).Header("符号").Width(80);
        columns.Add(row => row.Category).Header("类别").Width(100);
    }
    protected override async Task<ISugarQueryable<MeasureUnitOption>> BuildQueryAsync(DataSourceContext context)
    {
        var query = (await context.QueryAsync<MeasureUnit>()).Where(row => row.IsEnabled && !row.IsDeleted);
        if (context.HasKeyword(out var keyword))
            query = query.Where(row => row.Code.Contains(keyword) || row.Name.Contains(keyword));
        return query.Select(row => new MeasureUnitOption {
            Code = row.Code, Name = row.Name, Symbol = row.Symbol, Category = row.Category, Precision = row.Precision
        });
    }
}

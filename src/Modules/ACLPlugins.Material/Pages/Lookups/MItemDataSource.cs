using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.DataSources;
using SqlSugar;
namespace ACLPlugins.Material.Services;

[DataSource("MItem")]
public class MItemDataSource : DataSource<MItemOption>
{
    public override string Title => "选择物料";
    public override string ValueField => nameof(MItemOption.Id);
    public override string DisplayField => nameof(MItemOption.Name);
    protected override void BuildSearchFields(ACLPlugins.UI.Definition.ClientMetaModel.QueryFields<MItemOption> query)
    {
        query.BindProperty(row=>row.Code).Header("编码").SearchLike().EnableSearchOnEnter();
        query.BindProperty(row=>row.Name).Header("名称").SearchLike().EnableSearchOnEnter();
    }
    protected override void BuildColumns(DataSourceColumns<MItemOption> columns)
    {
        columns.Add(row=>row.Code).Header("物料编码").Width(140);
        columns.Add(row=>row.Name).Header("物料名称");
        columns.Add(row=>row.Model).Header("型号").Width(120);
        columns.Add(row=>row.Specification).Header("规格").Width(140);
        columns.Add(row=>row.Color).Header("颜色").Width(80);
        columns.Add(row=>row.Type).Header("形态").Width(90);
        columns.Add(row=>row.UnitCode).Header("单位").Width(80);
    }
    protected override async Task<ISugarQueryable<MItemOption>> BuildQueryAsync(DataSourceContext context)
    {
        var query=(await context.QueryAsync<MItem>()).Where(row=>row.IsEnabled && !row.IsDeleted);
        if(context.HasKeyword(out var keyword))
            query=query.Where(row=>row.Code.Contains(keyword) || row.Name.Contains(keyword)
                || (row.ErpCode!=null && row.ErpCode.Contains(keyword))
                || (row.Model!=null && row.Model.Contains(keyword))
                || (row.Specification!=null && row.Specification.Contains(keyword))
                || (row.Color!=null && row.Color.Contains(keyword))
                || (row.DrawingNo!=null && row.DrawingNo.Contains(keyword))
                || (row.ShortDescription!=null && row.ShortDescription.Contains(keyword))
                || (row.GoodsBarcode!=null && row.GoodsBarcode.Contains(keyword)));
        return query.Select(row=>new MItemOption {
            Id=row.Id,Code=row.Code,Name=row.Name,Model=row.Model,Specification=row.Specification,
            Color=row.Color,Type=row.Type,UnitCode=row.UnitCode
        });
    }
}

[DataSource("MItem.ByCode")]
public sealed class MItemCodeDataSource : MItemDataSource
{
    public override string ValueField=>nameof(MItemOption.Code);
}

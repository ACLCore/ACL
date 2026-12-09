using ACLPlugins.Shared.Contracts;
using ACL.SharedEntities;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.DataSources;
using ACLPlugins.UI.Definition.ClientMetaModel;
using SqlSugar;
namespace ACLPlugins.SupplierManager.Services;

[DataSource("Supplier")]
public sealed class SupplierDataSource : DataSource<SupplierOption>
{
    public override string Title => "选择供应商";
    public override string ValueField => nameof(SupplierOption.Id);
    public override string DisplayField => nameof(SupplierOption.Name);
    protected override void BuildSearchFields(ACLPlugins.UI.Definition.ClientMetaModel.QueryFields<SupplierOption> query)
    {
        query.BindProperty(row=>row.Code).Header("编码").SearchLike().EnableSearchOnEnter();
        query.BindProperty(row=>row.Name).Header("名称").SearchLike().EnableSearchOnEnter();
    }
    protected override void BuildColumns(DataSourceColumns<SupplierOption> columns)
    {
        columns.Add(r => r.Code).Header("编码").Width(140);
        columns.Add(r => r.Name).Header("名称");
        columns.Add(r => r.Status).Header("状态").Width(100);
    }
    protected override async Task<ISugarQueryable<SupplierOption>> BuildQueryAsync(DataSourceContext context)
    {
        var query = (await context.QueryAsync<Supplier>()).Where(r => !r.IsDeleted && r.Status == SupplierStatus.启用);
        if (context.HasKeyword(out var keyword))
            query = query.Where(r => r.Code.Contains(keyword) || r.Name.Contains(keyword));
        return query.Select(r => new SupplierOption {
            Id = r.Id, Code = r.Code, Name = r.Name, Status = "启用"
        });
    }
}

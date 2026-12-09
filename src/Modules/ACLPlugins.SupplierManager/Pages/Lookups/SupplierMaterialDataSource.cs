using ACLPlugins.Abstractions.Routing;
using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.DataSources;
using SqlSugar;

namespace ACLPlugins.SupplierManager.Services;

[DataSource("SupplierMaterial")]
public sealed class SupplierMaterialDataSource : DataSource<SupplierMaterialOption>
{
    public override string Title => "选择供应商物料";
    public override string ValueField => nameof(SupplierMaterialOption.Id);
    public override string DisplayField => nameof(SupplierMaterialOption.Name);

    protected override void DefineParameters(ParameterBuilder parameters) => parameters.Required<long>("supplierId");
    protected override void BuildColumns(DataSourceColumns<SupplierMaterialOption> columns)
    {
        columns.Add(row => row.Code).Header("编码").Width(140);
        columns.Add(row => row.Name).Header("名称");
    }
    protected override async Task<ISugarQueryable<SupplierMaterialOption>> BuildQueryAsync(DataSourceContext context)
    {
        var supplierId = context.Require<long>("supplierId");
        if (supplierId <= 0) throw new InvalidRequestException("请先选择供应商。");
        var query = (await context.QueryAsync<SupplierMaterial>()).Where(row => !row.IsDeleted && row.SupplierId == supplierId);
        if (context.HasKeyword(out var keyword))
            query = query.Where(row => row.Code.Contains(keyword) || row.Name.Contains(keyword));
        return query.Select(row => new SupplierMaterialOption {
            Id = row.Id, Code = row.Code, Name = row.Name
        });
    }
}

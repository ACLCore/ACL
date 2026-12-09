using ACL.SharedEntities;
using ACLPlugins.Security;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.UI.Definition.DataSources;
using SqlSugar;
namespace ACLPlugins.Material.Services;

[DataSource("MItemPropertyDefinition")]
public sealed class MItemPropertyDefinitionDataSource : DataSource<MItemPropertyDefinitionOption>
{
    public override string Title => "选择物料属性";
    public override string ValueField => nameof(MItemPropertyDefinitionOption.Id);
    public override string DisplayField => nameof(MItemPropertyDefinitionOption.Name);
    protected override void BuildColumns(DataSourceColumns<MItemPropertyDefinitionOption> columns)
    {
        columns.Add(row => row.Code).Header("属性编码").Width(140);
        columns.Add(row => row.Name).Header("属性名称");
        columns.Add(row => row.PropertyType).Header("值类型").Width(90);
    }
    protected override async Task<ISugarQueryable<MItemPropertyDefinitionOption>> BuildQueryAsync(DataSourceContext context)
    {
        var query = (await context.QueryAsync<MItemPropertyDefinition>()).Where(row => row.IsEnabled && !row.IsDeleted);
        if (context.HasKeyword(out var keyword))
            query = query.Where(row => row.Code.Contains(keyword) || row.Name.Contains(keyword));
        return query.Select(row => new MItemPropertyDefinitionOption {
            Id = row.Id, Code = row.Code, Name = row.Name, PropertyType = row.PropertyType
        });
    }
}

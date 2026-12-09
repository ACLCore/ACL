using ACL.SharedEntities;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Security;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.UI.Definition.DataSources;
namespace ACLPlugins.Core.Rbac.Services;

[DataSource("UserGroup.Scope")]
public sealed class GroupScopeDataSource:TreeDataSource<OrganizationOption>
{
    public override string Title=>"选择组织节点";
    public override string ValueField=>nameof(OrganizationOption.OrgCode);
    public override string DisplayField=>nameof(OrganizationOption.OrgName);
    protected override string NodeField=>nameof(OrganizationOption.Id);
    protected override string ParentField=>nameof(OrganizationOption.ParentId);
    protected override void DefineParameters(ParameterBuilder parameters)=>parameters.Required<long>("groupId");
    protected override void BuildColumns(DataSourceColumns<OrganizationOption> columns)
    {
        columns.Add(row=>row.OrgName).Header("组织节点");
        columns.Add(row=>row.OrgCode).Header("编码").Width(140);
    }
    protected override async Task<IReadOnlyList<OrganizationOption>> BuildTreeAsync(DataSourceContext context)
    {
        var id=context.Require<long>("groupId");
        var query=await context.QueryAsync<SysUserGroup>();
        var group=await query.Where(row=>row.Id==id && !row.IsDeleted).FirstAsync()
            ?? throw new NotFoundException("用户组不存在或不可访问。");
        var services=context.GetRequiredService<IServiceProvider>();
        await GroupScopeRules.ValidateAsync(group.OrgId,services);
        IEnumerable<SysOrg> nodes=(await OrganizationVisibility.LoadAsync(services)).Scope(group.OrgId!).Nodes;
        return nodes.Select(row=>new OrganizationOption {Id=row.Id,ParentId=row.ParentId,OrgCode=row.OrgCode,OrgName=row.OrgName}).ToArray();
    }
    protected override bool MatchesKeyword(OrganizationOption row,string keyword)
        =>row.OrgCode.Contains(keyword,StringComparison.OrdinalIgnoreCase) || row.OrgName.Contains(keyword,StringComparison.OrdinalIgnoreCase);
}

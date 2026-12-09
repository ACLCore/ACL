using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.Security;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.UI.Definition.ClientMetaModel;
using ACLPlugins.UI.Definition.DataSources;
namespace ACLPlugins.Core.Users.Services;

[DataSource("Organization.ByCode")]
public class OrganizationDataSource:TreeDataSource<OrganizationOption>
{
    public override string Title=>"选择组织";
    public override string ValueField=>nameof(OrganizationOption.OrgCode);
    public override string DisplayField=>nameof(OrganizationOption.OrgName);
    protected override string NodeField=>nameof(OrganizationOption.Id);
    protected override string ParentField=>nameof(OrganizationOption.ParentId);
    protected override void BuildColumns(DataSourceColumns<OrganizationOption> columns)
    {
        columns.Add(row=>row.OrgName).Header("组织名称");
        columns.Add(row=>row.OrgCode).Header("组织编码").Width(140);
    }
    protected virtual async Task<IReadOnlyList<SysOrg>> VisibleNodesAsync(DataSourceContext context)
        =>(await OrganizationVisibility.LoadAsync(context.GetRequiredService<IServiceProvider>())).Nodes.Where(row=>row.IsEnabled).ToArray();
    protected override async Task<IReadOnlyList<OrganizationOption>> BuildTreeAsync(DataSourceContext context)
    {
        var rows=await VisibleNodesAsync(context);
        return rows.OrderBy(row=>row.SortOrder).ThenBy(row=>row.OrgCode,StringComparer.Ordinal)
            .Select(row=>new OrganizationOption{Id=row.Id,ParentId=row.ParentId,OrgCode=row.OrgCode,OrgName=row.OrgName}).ToArray();
    }
    protected override bool MatchesKeyword(OrganizationOption row,string keyword)
        =>row.OrgCode.Contains(keyword,StringComparison.OrdinalIgnoreCase) || row.OrgName.Contains(keyword,StringComparison.OrdinalIgnoreCase);
}
[DataSource("Organization.ById")]
public sealed class OrganizationIdDataSource:OrganizationDataSource
{
    public override string ValueField=>nameof(OrganizationOption.Id);
}
[DataSource("Organization.Scope")]
public sealed class OrganizationScopeDataSource:OrganizationDataSource
{
    protected override void DefineParameters(ParameterBuilder parameters)=>parameters.Required<string>("orgId");
    protected override async Task<IReadOnlyList<SysOrg>> VisibleNodesAsync(DataSourceContext context)
    {
        var visibility=await OrganizationVisibility.LoadAsync(context.GetRequiredService<IServiceProvider>());
        return visibility.Scope(context.Require<string>("orgId")).Nodes;
    }
}

[DataSource("Organization.Login")]
public class LoginOrganizationDataSource:OrganizationDataSource
{
    public override string Title=>"选择登录组织";
    protected override async Task<IReadOnlyList<SysOrg>> VisibleNodesAsync(DataSourceContext context)
        =>(await OrganizationVisibility.LoadAsync(context.GetRequiredService<IServiceProvider>())).LoginOrganizations;
}

[DataSource("Organization.Role")]
public sealed class RoleOrganizationDataSource : LoginOrganizationDataSource
{
    public override string Title => "选择角色组织";
    protected override async Task<IReadOnlyList<SysOrg>> VisibleNodesAsync(DataSourceContext context)
    {
        var nodes = (await base.VisibleNodesAsync(context)).ToList();
        var current = context.GetRequiredService<ICurrentUserService>();
        if (await current.IsUnrestrictedAsync())
            nodes.Add(new SysOrg { Id = long.MaxValue, OrgCode = IHasOrg.Global, OrgName = IHasOrg.Global, IsEnabled = true });
        return nodes;
    }
}

[DataSource("UserOrganization.Scope")]
public sealed class UserOrganizationScopeDataSource:OrganizationDataSource
{
    protected override void DefineParameters(ParameterBuilder parameters)=>parameters.Required<long>("userOrgId");
    protected override async Task<IReadOnlyList<SysOrg>> VisibleNodesAsync(DataSourceContext context)
    {
        var services=context.GetRequiredService<IServiceProvider>();
        var link=await UserOrgAuthorizationRules.RequireAsync(context.Require<long>("userOrgId"),services);
        return (await OrganizationVisibility.LoadAsync(services)).Scope(link.OrgId).Nodes;
    }
}

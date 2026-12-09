using ACL.SharedEntities;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.DataSources;
using SqlSugar;
namespace ACLPlugins.Core.Rbac.Services;

[DataSource("SysRole")]
public sealed class SysRoleDataSource : DataSource<SysRoleOption>
{
    public override string Title=>"选择角色";
    public override string ValueField=>nameof(SysRoleOption.Id);
    public override string DisplayField=>nameof(SysRoleOption.RoleName);
    protected override void BuildColumns(DataSourceColumns<SysRoleOption> columns)
    {
        columns.Add(row=>row.RoleCode).Header("角色编码").Width(140);
        columns.Add(row=>row.RoleName).Header("角色名称");
    }
    protected override async Task<ISugarQueryable<SysRoleOption>> BuildQueryAsync(DataSourceContext context)
    {
        var query=(await context.QueryAsync<SysRole>()).Where(row=>row.IsEnabled && !row.IsDeleted);
        if(context.Purpose==QueryPurpose.SelectedValues)
        {
            var ids=context.SelectedKeys<long>();query=query.Where(row=>ids.Contains(row.Id));
        }
        else if(context.HasKeyword(out var keyword))query=query.Where(row=>row.RoleCode.Contains(keyword) || row.RoleName.Contains(keyword));
        return query.OrderBy(row=>row.Id).Select(row=>new SysRoleOption {Id=row.Id,RoleCode=row.RoleCode,RoleName=row.RoleName});
    }
}

[DataSource("SysUserGroup")]
public sealed class SysUserGroupDataSource : DataSource<SysUserGroupOption>
{
    public override string Title=>"选择用户组";
    public override string ValueField=>nameof(SysUserGroupOption.Id);
    public override string DisplayField=>nameof(SysUserGroupOption.GroupName);
    protected override void BuildColumns(DataSourceColumns<SysUserGroupOption> columns)
    {
        columns.Add(row=>row.GroupCode).Header("组编码").Width(140);
        columns.Add(row=>row.GroupName).Header("组名称");
    }
    protected override async Task<ISugarQueryable<SysUserGroupOption>> BuildQueryAsync(DataSourceContext context)
    {
        var query=(await context.QueryAsync<SysUserGroup>()).Where(row=>row.IsEnabled && !row.IsDeleted);
        if(context.Purpose==QueryPurpose.SelectedValues)
        {
            var ids=context.SelectedKeys<long>();query=query.Where(row=>ids.Contains(row.Id));
        }
        else if(context.HasKeyword(out var keyword))query=query.Where(row=>row.GroupCode.Contains(keyword) || row.GroupName.Contains(keyword));
        return query.OrderBy(row=>row.Id).Select(row=>new SysUserGroupOption {Id=row.Id,GroupCode=row.GroupCode,GroupName=row.GroupName});
    }
}

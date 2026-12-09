using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.DataSources;
namespace ACLPlugins.Core.Rbac.Services;

[DataSource("UserGroup.Members")]
public class GroupMemberDataSource : FieldDataSource<MemberCandidate>
{
    public override string Title => "添加组员";
    public override string ValueField => nameof(MemberCandidate.Id);
    public override string DisplayField => nameof(MemberCandidate.UserName);
    protected override void DefineParameters(ParameterBuilder parameters)
    {
        parameters.Optional<long>("groupId");
        parameters.Optional<string>("orgId");
    }
    protected override void BuildColumns(DataSourceColumns<MemberCandidate> columns)
    {
        columns.Add(row => row.UserCode).Header("工号").Width(120);
        columns.Add(row => row.UserName).Header("姓名").Width(120);
        columns.Add(row => row.OrgIds).Header("所属组织");
    }
    protected override async Task<DataSourceRows<MemberCandidate>> LoadRowsAsync(DataSourceContext context)
    {
        var selected = context.Purpose == QueryPurpose.SelectedValues ? context.SelectedKeys<long>() : null;
        var page = await FetchAsync(context, selected);
        return new(page.Items.Cast<MemberCandidate>().ToArray(), page.Total);
    }
    protected virtual async Task<ACLPlugins.Data.PagedResult<object>> FetchAsync(DataSourceContext context, IReadOnlyCollection<long>? selected)
    {
        var user = context.GetRequiredService<ICurrentUserService>();
        if (!await user.HasPermissionAsync("CMD.Core.Rbac.SysUserGroupMember.Add") &&
            !await user.HasPermissionAsync("CMD.Core.Rbac.SysUserGroup.Add") &&
            !await user.HasPermissionAsync("CMD.Core.Rbac.SysUserGroup.Save"))
            throw new ForbiddenException("无权维护用户组成员。");
        var groups = context.GetRequiredService<IUserGroupAppService>();
        var size = selected?.Count ?? context.PageSize;
        var keyword = context.HasKeyword(out var text) ? text : null;
        if (context.TryGet<long>("groupId", out var groupId) && groupId > 0)
            return await groups.SearchMemberCandidatesAsync(groupId, keyword, context.PageIndex, size, selected);
        if (groupId < 0) throw new InvalidRequestException("用户组标识无效。");
        if (context.TryGet<string>("orgId", out var orgId) && !string.IsNullOrWhiteSpace(orgId))
            return await groups.SearchMemberCandidatesByOrgAsync(orgId, keyword, context.PageIndex, size, selected);
        throw new InvalidRequestException("请先选择所属组织。");
    }
}

[DataSource("UserGroup.Roles")]
public sealed class GroupRoleDataSource : FieldDataSource<RoleCandidate>
{
    public override string Title => "分配角色";
    public override string ValueField => nameof(RoleCandidate.Id);
    public override string DisplayField => nameof(RoleCandidate.RoleName);
    protected override void DefineParameters(ParameterBuilder parameters)
    {
        parameters.Optional<long>("groupId");
        parameters.Optional<string>("orgId");
    }
    protected override void BuildColumns(DataSourceColumns<RoleCandidate> columns)
    {
        columns.Add(row => row.RoleCode).Header("角色编码").Width(140);
        columns.Add(row => row.RoleName).Header("角色名称").Width(140);
        columns.Add(row => row.Description).Header("说明");
    }
    protected override async Task<DataSourceRows<RoleCandidate>> LoadRowsAsync(DataSourceContext context)
    {
        var user = context.GetRequiredService<ICurrentUserService>();
        if (!await user.HasPermissionAsync("CMD.Core.Rbac.SysUserGroupRole.Add") &&
            !await user.HasPermissionAsync("CMD.Core.Rbac.SysUserGroup.Add") &&
            !await user.HasPermissionAsync("CMD.Core.Rbac.SysUserGroup.Save"))
            throw new ForbiddenException("无权维护用户组角色。");
        context.TryGet<long>("groupId", out var groupId);
        if (groupId < 0) throw new InvalidRequestException("用户组标识无效。");
        context.TryGet<string>("orgId", out var orgId);
        var selected = context.Purpose == QueryPurpose.SelectedValues ? context.SelectedKeys<long>() : null;
        var page = await context.GetRequiredService<IUserGroupAppService>().SearchRoleCandidatesAsync(groupId,
            context.HasKeyword(out var keyword) ? keyword : null, context.PageIndex, selected?.Count ?? context.PageSize, orgId, selected);
        return new(page.Items.Cast<RoleCandidate>().ToArray(), page.Total);
    }
}

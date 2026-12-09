using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.Security;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.UI.Definition.DataSources;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
namespace ACLPlugins.Core.Rbac.Services;

[DataSource("Role.Users")]
public sealed class RoleUserDataSource : DataSource<SysUserOption>
{
    public override string Title => "添加用户";
    public override string ValueField => nameof(SysUserOption.Id);
    public override string DisplayField => nameof(SysUserOption.UserName);
    protected override void DefineParameters(ParameterBuilder parameters) => parameters.Required<long>("roleId");
    protected override void BuildColumns(DataSourceColumns<SysUserOption> columns)
    {
        columns.Add(row => row.UserCode).Header("用户账号").Width(140);
        columns.Add(row => row.UserName).Header("用户名称");
    }
    protected override async Task<ISugarQueryable<SysUserOption>> BuildQueryAsync(DataSourceContext context)
    {
        var current = context.GetRequiredService<ICurrentUserService>();
        if (!await current.HasPermissionAsync("CMD.Core.Rbac.SysRoleMember.Add"))
            throw new ACLPlugins.Abstractions.Routing.ForbiddenException("无权维护用户角色关系。");
        var roleId = context.Require<long>("roleId");
        var roles = await context.QueryAsync<SysRole>();
        var role = roleId <= 0 ? null : await roles.Where(row => row.Id == roleId && !row.IsDeleted).FirstAsync();
        if (role == null)
            throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请先选择可访问的角色。");
        if (role.IsAdmin)
            throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("管理员角色不能通过普通角色成员表分配。");

        var db = context.GetRequiredService<ISqlSugarClient>();
        var roleOrgs = await SysRoleOrganizations.GetOrgCodesAsync(db, role.Id);
        if (roleOrgs.Count == 0)
            throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("该角色没有所属组织范围。");
        var unrestricted = await current.IsUnrestrictedAsync();
        var guard = context.GetRequiredService<IServiceProvider>().GetService<IOrgMembershipGuard>();
        if (!unrestricted && guard != null)
            await guard.EnsureCanAssignRoleAsync(role.Id);
        var candidateOrgIds = roleOrgs.Contains(IHasOrg.Global, StringComparer.Ordinal)
            ? (unrestricted ? await db.Queryable<SysUserOrg>().Where(row => !row.IsDeleted).Select(row => row.OrgId).Distinct().ToListAsync() : new List<string>())
            : roleOrgs;
        var candidateUserIds = candidateOrgIds.Count == 0 ? new List<long>() : await db.Queryable<SysUserOrg>()
            .Where(row => candidateOrgIds.Contains(row.OrgId) && !row.IsDeleted)
            .Select(row => row.UserId).Distinct().ToListAsync();
        var unaffiliated = await db.Queryable<SysUser>()
            .Where(row => row.IsEnabled && !row.IsDeleted)
            .Where(row => !SqlFunc.Subqueryable<SysUserOrg>().Where(org => org.UserId == row.Id && !org.IsDeleted).Any())
            .Select(row => row.Id).ToListAsync();
        if (unaffiliated.Count > 0)
            candidateUserIds = candidateUserIds.Concat(unaffiliated).Distinct().ToList();
        var query = (await context.QueryAsync<SysUser>())
            .Where(row => row.IsEnabled && !row.IsDeleted && candidateUserIds.Contains(row.Id));
        if (context.Purpose != QueryPurpose.SelectedValues)
        {
            var existing = await db.Queryable<SysUserOrgRole>()
                .Where(row => row.RoleId == roleId && !row.IsDeleted).Select(row => row.UserId).ToListAsync();
            if (existing.Count > 0) query = query.Where(row => !existing.Contains(row.Id));
        }
        if (context.HasKeyword(out var keyword))
            query = query.Where(row => row.UserCode.Contains(keyword) || row.UserName.Contains(keyword));
        return query.Select(row => new SysUserOption {
            Id = row.Id, UserCode = row.UserCode, UserName = row.UserName, IsEnabled = row.IsEnabled, AccountStatus = "启用"
        });
    }

}

using ACLPlugins.Security;
using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.Shared.Contracts;
using ACLPlugins.UI.Definition.DataSources;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
namespace ACLPlugins.Core.Users.Services;

[DataSource("User.Roles")]
public sealed class UserRoleDataSource : DataSource<SysRoleOption>
{
    public override string Title => "添加角色";
    public override string ValueField => nameof(SysRoleOption.Id);
    public override string DisplayField => nameof(SysRoleOption.RoleName);
    protected override void DefineParameters(ParameterBuilder parameters)
    {
        parameters.Optional<long>("userId");
        parameters.Optional<string>("orgCodes");
    }
    protected override void BuildColumns(DataSourceColumns<SysRoleOption> columns)
    {
        columns.Add(row => row.RoleCode).Header("角色编码").Width(140);
        columns.Add(row => row.RoleName).Header("角色名称");
    }
    protected override async Task<ISugarQueryable<SysRoleOption>> BuildQueryAsync(DataSourceContext context)
    {
        var current = context.GetRequiredService<ICurrentUserService>();
        if (!await current.HasPermissionAsync("CMD.Core.Users.SysUserRoleLink.Add"))
            throw new ACLPlugins.Abstractions.Routing.ForbiddenException("无权维护用户角色关系。");

        var userId = context.TryGet<long>("userId", out var uid) ? uid : 0L;
        var rawOrgCodes = context.TryGet<string>("orgCodes", out var raw) ? raw : null;
        var stagedOrgs = string.IsNullOrWhiteSpace(rawOrgCodes)
            ? new List<string>()
            : rawOrgCodes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.Ordinal).ToList();

        var userOrgIds = new HashSet<string>(stagedOrgs, StringComparer.Ordinal);
        if (userId > 0)
        {
            var users = await context.QueryAsync<SysUser>();
            if (!await users.Where(row => row.Id == userId && !row.IsDeleted).AnyAsync())
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请先选择可访问的用户。");

            var memberships = await (await context.QueryAsync<SysUserOrg>())
                .Where(row => row.UserId == userId && !row.IsDeleted).ToListAsync();
            foreach (var m in memberships)
                if (!string.IsNullOrWhiteSpace(m.OrgId))
                    userOrgIds.Add(m.OrgId);
        }

        var unrestricted = await current.IsUnrestrictedAsync();
        var guard = context.GetRequiredService<IServiceProvider>().GetService<IOrgMembershipGuard>();
        IReadOnlyCollection<string>? managed = null;
        if (!unrestricted)
            managed = guard == null
                ? (string.IsNullOrWhiteSpace(current.OrgId) ? Array.Empty<string>() : new[] { current.OrgId })
                : await guard.GetManagedOrgCodesAsync();

        var query = (await context.QueryAsync<SysRole>())
            .Where(row => row.IsEnabled && !row.IsDeleted && !row.IsAdmin);
        if (context.HasKeyword(out var keyword))
            query = query.Where(row => row.RoleCode.Contains(keyword) || row.RoleName.Contains(keyword));
        var candidates = await query.ToListAsync();
        var roleIds = candidates.Select(row => row.Id).ToList();
        if (roleIds.Count == 0)
            return query.Where(row => row.Id < 0).Select(row => new SysRoleOption { Id = row.Id, RoleCode = row.RoleCode, RoleName = row.RoleName });

        var scopes = await context.GetRequiredService<ISqlSugarClient>().Queryable<SysRoleOrg>()
            .Where(row => roleIds.Contains(row.RoleId) && !row.IsDeleted).ToListAsync();
        var byRole = scopes.GroupBy(row => row.RoleId).ToDictionary(group => group.Key,
            group => group.Select(row => row.OrgId).Distinct(StringComparer.Ordinal).ToList());
        var existingIds = context.Purpose == QueryPurpose.SelectedValues || userId <= 0
            ? new HashSet<long>()
            : (await context.GetRequiredService<ISqlSugarClient>().Queryable<SysUserOrgRole>()
                .Where(row => row.UserId == userId && !row.IsDeleted).Select(row => row.RoleId).ToListAsync()).ToHashSet();
        var eligibleIds = candidates.Where(role =>
        {
            if (existingIds.Contains(role.Id) || !byRole.TryGetValue(role.Id, out var roleOrgs) || roleOrgs.Count == 0)
                return false;
            if (userOrgIds.Count == 0)
            {
                if (roleOrgs.Contains(IHasOrg.Global, StringComparer.Ordinal))
                    return unrestricted;
                return unrestricted || (managed != null && roleOrgs.All(org => managed.Contains(org, StringComparer.Ordinal)));
            }
            if (roleOrgs.Contains(IHasOrg.Global, StringComparer.Ordinal))
                return unrestricted;
            return roleOrgs.Intersect(userOrgIds, StringComparer.Ordinal).Any()
                && (unrestricted || roleOrgs.All(org => managed!.Contains(org, StringComparer.Ordinal)));
        }).Select(role => role.Id).ToList();
        return query.Where(row => eligibleIds.Contains(row.Id))
            .Select(row => new SysRoleOption { Id = row.Id, RoleCode = row.RoleCode, RoleName = row.RoleName });
    }
}

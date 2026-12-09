using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services;

/// <summary>每个授权来源保持角色和范围绑定，只合并授予当前操作的来源。</summary>
public sealed class OrganizationDataScope(ISqlSugarClient db, ICurrentUserService current, IPermissionImplications? implications = null) : IOrganizationDataScope
{
    public async Task<IReadOnlyCollection<string>> GetNodeCodesAsync(string permissionCode)
    {
        if (string.IsNullOrWhiteSpace(permissionCode) || string.IsNullOrWhiteSpace(current.UserId) || string.IsNullOrWhiteSpace(current.OrgId)
            || (current is CurrentUserService session && !await session.ValidateSecurityStampAsync())) return Array.Empty<string>();
        var eligible = OrganizationScopeNodes.Eligible(await db.Queryable<SysOrg>().Where(x => !x.IsDeleted).ToListAsync(), current.OrgId);
        if (eligible.Count == 0) return Array.Empty<string>();
        if (current.IsAdmin) return eligible;
        var uid = await RbacCurrentUser.ResolveIdAsync(db, current);
        var memberships = await db.Queryable<SysUserOrg>().Where(x => x.UserId == uid && x.OrgId == current.OrgId && !x.IsDeleted).ToListAsync();
        if (memberships.Count != 1) return Array.Empty<string>();
        var member = memberships[0];
        var links = await EffectiveRoleQuery.LoadLinksAsync(db, uid, current.OrgId);
        var roleIds = links.Select(x => x.RoleId).Distinct().ToList();
        if (roleIds.Count == 0) return Array.Empty<string>();
        var grants = await db.Queryable<SysPermGrant>().Where(x => roleIds.Contains(x.RoleId) && !x.IsDeleted).ToListAsync();
        var disabledModules = (await db.Queryable<SysModule>().Where(x => !x.IsEnabled).Select(x => x.ModuleCode).ToListAsync())
            .Select(PermissionCodes.NormalizeModule).ToHashSet(StringComparer.Ordinal);
        var permissions = implications ?? new PermissionImplications();
        var permittedRoles = grants.GroupBy(x => x.RoleId)
            .Where(g => PermissionCodes.GrantedContains(permissions.Expand(g.Select(x => x.PermissionCode), code => !PermissionCodes.TryParse(code, out var module, out _, out _) || !disabledModules.Contains(module)).EffectiveCodes, permissionCode))
            .Select(g => g.Key).ToHashSet();
        var permitted = links.Where(x => permittedRoles.Contains(x.RoleId)).ToList();
        var result = new HashSet<string>(StringComparer.Ordinal);
        if (permitted.Any(x => x.GroupId == null))
        {
            result.UnionWith(await db.Queryable<SysUserOrgScope>().Where(x => x.UserOrgId == member.Id && !x.IsDeleted).Select(x => x.NodeCode).ToListAsync());
        }
        var groupIds = permitted.Where(x => x.GroupId.HasValue).Select(x => x.GroupId!.Value).Distinct().ToList();
        if (groupIds.Count > 0)
        {
            var groups = await db.Queryable<SysUserGroup>().Where(x => groupIds.Contains(x.Id) && x.OrgId == current.OrgId && x.IsEnabled && !x.IsDeleted).ToListAsync();
            var specified = groups.Select(x => x.Id).ToList();
            if (specified.Count > 0)
                result.UnionWith(await db.Queryable<SysUserGroupScope>().Where(x => specified.Contains(x.GroupId) && !x.IsDeleted).Select(x => x.NodeCode).ToListAsync());
        }
        result.Remove(current.OrgId); // 所属组织仅定义边界，旧的本级勾选不构成数据节点授权。
        result.IntersectWith(eligible);
        return result;
    }
}

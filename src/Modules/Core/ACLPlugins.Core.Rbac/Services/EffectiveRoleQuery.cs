using ACL.SharedEntities;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services;

public readonly record struct EffectiveRoleLink(long RoleId, long? GroupId);
public sealed class EffectiveRoleGrant
{
    public long RoleId { get; set; }
    public bool IsAdmin { get; set; }
}

/// <summary>角色只在当前组织生效。直接组织角色与用户组角色保留各自来源。</summary>
public static class EffectiveRoleQuery
{
    public static async Task<List<EffectiveRoleLink>> LoadLinksAsync(ISqlSugarClient db, long userId, string? orgId = null)
        => (await UserOrganizationRoles.LoadLinksAsync(db, userId, orgId)).Select(x => new EffectiveRoleLink(x.RoleId, x.GroupId)).ToList();

    public static async Task<List<EffectiveRoleGrant>> LoadRolesAsync(ISqlSugarClient db, long userId, string? orgId = null)
        => (await UserOrganizationRoles.LoadLinksAsync(db, userId, orgId))
            .DistinctBy(x => x.RoleId)
            .Select(x => new EffectiveRoleGrant { RoleId = x.RoleId, IsAdmin = false }).ToList();

    public static async Task<List<long>> LoadRoleIdsAsync(ISqlSugarClient db, long userId, string? orgId = null)
        => (await LoadLinksAsync(db, userId, orgId)).Select(x => x.RoleId).Distinct().ToList();
}

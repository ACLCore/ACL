using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACL.SharedEntities;

/// <summary>
/// 组织维护、选择器和授权树共用的当前用户可见性快照。
/// 完整树仅用于边界判断；调用者只能取得经过管理权限过滤的节点。
/// 不缓存跨请求状态，切换组织或撤销授权后的下一次查询重新计算。
/// </summary>
public sealed class OrganizationVisibility
{
    private readonly List<SysOrg> rows;
    private readonly IReadOnlyCollection<string>? managed;
    private OrganizationVisibility(List<SysOrg> rows, IReadOnlyCollection<string>? managed)
    { this.rows = rows; this.managed = managed; }

    public static Task<OrganizationVisibility> LoadAsync(IServiceProvider sp)
        => LoadAsync(sp.GetRequiredService<ISqlSugarClient>(),
            sp.GetService<ACLPlugins.Security.IOrgMembershipGuard>(),
            sp.GetService<ACLPlugins.Security.ICurrentUserService>());

    public static async Task<OrganizationVisibility> LoadAsync(ISqlSugarClient db,
        ACLPlugins.Security.IOrgMembershipGuard? guard, ACLPlugins.Security.ICurrentUserService? current)
    {
        guard = ACLPlugins.Security.OrgMembershipGuards.Require(guard, current);
        var managed = guard == null ? null : await guard.GetManagedOrgCodesAsync();
        var rows = await db.Queryable<SysOrg>().Where(x => !x.IsDeleted).ToListAsync();
        return new(rows, managed == null ? null : new HashSet<string>(managed, StringComparer.Ordinal));
    }

    public List<SysOrg> Nodes => rows.Where(x => managed == null || managed.Contains(x.OrgCode))
        .OrderBy(x => x.SortOrder).ThenBy(x => x.OrgCode, StringComparer.Ordinal).ToList();

    public List<SysOrg> LoginOrganizations => Nodes.Where(x => x.IsLoginOrg
        && OrganizationScopeNodes.Eligible(rows, x.OrgCode).Count > 0).ToList();

    public VisibleScopeNodes Scope(string orgCode)
    {
        if (OrganizationScopeNodes.Eligible(rows, orgCode).Count == 0)
            throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择启用且允许登录的组织。");
        return OrganizationScopeNodes.Visible(rows, orgCode, managed);
    }
}

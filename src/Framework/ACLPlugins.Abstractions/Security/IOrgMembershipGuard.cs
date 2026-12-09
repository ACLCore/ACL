using System.Collections.Generic;
using System.Threading.Tasks;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 组织管理员的管理范围检查。全局管理员不受限；其他人只能管自己作为组织管理员的节点及其下级。
    /// 这里只限定"能管哪些行"，能不能做某个操作仍看权限码。取不到实现时调用方应一律拒绝（只放行全局管理员）。
    /// 所有 Ensure* 不满足时抛 <see cref="System.InvalidOperationException"/>。
    /// </summary>
    public interface IOrgMembershipGuard
    {
        /// <summary>当前用户能管的组织编码（含下级）。null 表示不受限。</summary>
        Task<IReadOnlyCollection<string>?> GetManagedOrgCodesAsync();

        /// <summary>当前用户能看到的用户 Id。null 表示不受限。</summary>
        Task<IReadOnlyCollection<long>?> GetManagedUserIdsAsync();

        /// <summary>普通用户只能查看当前有效登录组织的成员；默认拒绝。</summary>
        Task<IReadOnlyCollection<long>> GetSessionUserIdsAsync()
            => Task.FromResult<IReadOnlyCollection<long>>(System.Array.Empty<long>());

        /// <summary>新建用户：同一次保存里至少带一个范围内的组织，且全部在范围内。</summary>
        Task EnsureCanCreateUserAsync(IReadOnlyCollection<string> orgCodes, bool isAdmin);

        /// <summary>改或删用户主档、角色：用户的全部组织都在范围内，且不是超级管理员。</summary>
        Task EnsureCanManageUserAsync(long userId);

        /// <summary>组织管理员不能改自己的组织，也不能改超级管理员的组织。</summary>
        Task EnsureCanEditMembershipsOfAsync(long userId);

        /// <summary>增删改一条成员关系。组织管理员标记只有全局管理员能设置或撤销。</summary>
        Task EnsureCanManageMembershipAsync(string orgCode, bool touchesOrgAdmin);

        /// <summary>分配角色防提权：不能是管理员角色，权限码必须是自己有效权限的子集。</summary>
        Task EnsureCanAssignRoleAsync(long roleId);

        /// <summary>增删改组织节点：节点、原父级、新父级都在范围内，且不能动自己被授权的根节点。</summary>
        Task EnsureCanManageOrgAsync(long nodeId, long oldParentId, long newParentId);

        /// <summary>
        /// 一条用户-组织关系变了之后调用：写 RBAC 审计（组织成员、组织管理员），清该用户的权限缓存；
        /// kick=true 时同时刷新 SecurityStamp，旧登录凭证失效，重新登录后拿到新的当前组织。
        /// </summary>
        Task RecordMembershipChangeAsync(long userId, string? removedOrgId, bool removedWasOrgAdmin, string? addedOrgId, bool addedIsOrgAdmin, bool kick);
    }

    /// <summary>取守卫的统一约定：取不到实现时只放行全局管理员，其余一律拒绝。</summary>
    public static class OrgMembershipGuards
    {
        /// <summary>返回守卫；取不到且当前用户是全局管理员时返回 null（表示不受限），否则抛异常。</summary>
        public static IOrgMembershipGuard? Require(IOrgMembershipGuard? guard, ICurrentUserService? current)
        {
            if (guard != null) return guard;
            if (current?.IsAdmin == true) return null;
            throw new System.InvalidOperationException("组织权限服务不可用，只有全局管理员能管理用户。");
        }
    }
}

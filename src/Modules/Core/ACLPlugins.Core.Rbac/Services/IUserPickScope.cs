using System.Collections.Generic;
using System.Threading.Tasks;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 选人 / 加人范围：角色成员与用户组成员共用。
    /// Lookup 语义与 <see cref="UserAdminRowFilter"/> 对齐——平台管理员与非组织管理员不收窄；
    /// 组织管理员仅可管用户。组候选人在此之上再叠组 OrgId 子树等业务过滤。
    /// </summary>
    public interface IUserPickScope
    {
        /// <summary>
        /// Lookup 用的用户 Id 集合。null = 不按组织管理范围收窄；
        /// 非空 = 仅这些 Id（组织管理员）。
        /// </summary>
        Task<IReadOnlyCollection<long>?> GetPickableUserIdsAsync();

        /// <summary>
        /// 保存时是否对每人调用 <see cref="ACLPlugins.Security.IOrgMembershipGuard.EnsureCanManageUserAsync"/>。
        /// 平台管理员为 false；组织管理员与非组织管理员为 true。
        /// </summary>
        Task<bool> MustEnforceManageOnSaveAsync();
    }
}

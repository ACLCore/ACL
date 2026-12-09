using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 用户与用户组的关系维护。实现由 RBAC 模块提供，带组织范围校验、审计与权限缓存失效。
    /// 用户模块从「用户 → 所属组」这一侧加入用户组时走这里，不要自己往中间表插行：
    /// 进组就拿到组上的角色，漏掉校验等于开了一条提权通道。
    /// 取不到实现时调用方应一律拒绝——与 <see cref="IOrgMembershipGuard"/> 同一套约定。
    /// </summary>
    public interface IUserGroupMembership
    {
        /// <summary>
        /// 这个人能不能加进这个组：人要在操作人管理范围内，组上的角色要是操作人能分配的，
        /// 组织级组只收该组织的人。不满足时抛 <see cref="System.InvalidOperationException"/>，消息可直接给用户看。
        /// </summary>
        Task EnsureCanJoinAsync(long groupId, long userId);

        /// <summary>加入用户组，已在组内的忽略。写审计并失效该用户的权限缓存。</summary>
        Task JoinAsync(long groupId, long userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// 成员关系已经由调用方的保存管道写进中间表（子表点「保存」提交）之后调用：
        /// 补写审计并失效相关用户的权限缓存。校验仍须在写入前用 <see cref="EnsureCanJoinAsync"/> 做。
        /// </summary>
        Task OnMembershipSavedAsync(long groupId, long[] joined, long[] left);

        /// <summary>这个角色能不能挂到这个组上：组要存在，角色要在操作人可分配范围内。</summary>
        Task EnsureRoleAssignableAsync(long groupId, long roleId);

        /// <summary>把组改成组织级（或换组织）前，现有成员必须都属于该组织。</summary>
        Task EnsureMembersFitOrgAsync(long groupId, string? orgId);

        /// <summary>删除组前：组里不能有操作人数据范围外的成员。</summary>
        Task EnsureCanDeleteGroupAsync(long groupId);

        /// <summary>组角色已由调用方写进中间表之后调用：补写审计并失效组内成员的权限缓存。</summary>
        Task OnGroupRolesSavedAsync(long groupId, long[] assigned, long[] removed);
    }
}

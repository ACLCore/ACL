using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 把 <see cref="IUserGroupAppService"/> 的「组 → 人」入口按「人 → 组」的方向暴露给其它模块。
    /// 只是转调，校验、审计、缓存失效全在 UserGroupAppService 里，不在这里重写一份。
    /// </summary>
    public sealed class UserGroupMembershipAdapter : IUserGroupMembership
    {
        private readonly IUserGroupAppService _groups;
        private readonly IRbacAuditWriter _audit;
        private readonly IPermissionCacheInvalidator _cache;

        public UserGroupMembershipAdapter(IUserGroupAppService groups, IRbacAuditWriter audit, IPermissionCacheInvalidator cache)
        {
            _groups = groups;
            _audit = audit;
            _cache = cache;
        }

        public Task EnsureCanJoinAsync(long groupId, long userId)
            => _groups.EnsureCanAddMemberAsync(groupId, userId);

        public async Task JoinAsync(long groupId, long userId, CancellationToken cancellationToken = default)
            => await _groups.AddMembersAsync(groupId, new[] { userId }, cancellationToken);

        public async Task OnMembershipSavedAsync(long groupId, long[] joined, long[] left)
        {
            if (joined.Length == 0 && left.Length == 0) return;
            await _audit.RecordGroupMembersAsync(groupId, joined, left);
            await _cache.InvalidateUsersAsync(System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Concat(joined, left)));
        }

        public Task EnsureRoleAssignableAsync(long groupId, long roleId)
            => _groups.EnsureRoleAssignableAsync(groupId, roleId);

        public Task EnsureMembersFitOrgAsync(long groupId, string? orgId)
            => _groups.EnsureMembersFitOrgAsync(groupId, orgId);

        public Task EnsureCanDeleteGroupAsync(long groupId)
            => _groups.EnsureCanDeleteGroupAsync(groupId);

        public async Task OnGroupRolesSavedAsync(long groupId, long[] assigned, long[] removed)
        {
            if (assigned.Length == 0 && removed.Length == 0) return;
            await _audit.RecordGroupRolesAsync(groupId, assigned, removed);
            await _cache.InvalidateGroupMembersAsync(groupId);
        }
    }
}

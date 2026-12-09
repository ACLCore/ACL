using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Data;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>管理员设置组长。按组织管理范围校验，组里至少保留一名组长。</summary>
    public sealed partial class UserGroupAppService
    {
        private const string LastOwnerMessage = "用户组至少要保留一名组长。";

        public async Task SetMemberTypeAsync(
            long groupId, long userId, UserGroupMemberType type, CancellationToken cancellationToken = default)
        {
            using var loadAll = DataAuthContext.LoadAll("管理员按组织管理范围设置用户组成员类型");
            var guard = Guard();
            if (guard != null)
            {
                var group = await LoadGroupAsync(groupId);
                await guard.EnsureCanManageMembershipAsync(group.OrgId!, false);
                await guard.EnsureCanEditMembershipsOfAsync(userId);
            }

            var targetGroup = await LoadGroupAsync(groupId);
            var orgId = NormalizeOrgId(targetGroup.OrgId);
            if (type == UserGroupMemberType.Owner && orgId != null
                && !await BelongsToOrgAsync(userId, orgId) && await HasAnyOrgAsync(userId))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("用户不属于该组织，不能设为组长。");
            var members = await _db.Queryable<SysUserGroupMember>()
                .Where(m => m.GroupId == groupId && m.UserId == userId)
                .ToListAsync();
            var member = members
                .OrderByDescending(m => m.MemberType == UserGroupMemberType.Owner)
                .ThenBy(m => m.Id)
                .FirstOrDefault();
            if (member == null)
            {
                if (type != UserGroupMemberType.Owner)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("这个用户不在该用户组里，不能设置组员类型。");
                // 页签里刚加、还没点保存：按加人规则写入，直接就是组长
                await EnsureCanAddMemberAsync(groupId, userId);
                await _uow.ExecuteTransactionAsync(async () =>
                {
                    if (orgId != null) await GrantOrgWhenUnaffiliatedAsync(userId, orgId);
                    await _members.InsertAsync(new SysUserGroupMember
                    {
                        GroupId = groupId,
                        UserId = userId,
                        MemberType = UserGroupMemberType.Owner
                    }, cancellationToken);
                    await _audit.RecordGroupMembersAsync(groupId, new[] { userId }, Array.Empty<long>(), cancellationToken);
                    await _audit.RecordGroupOwnersAsync(groupId, new[] { userId }, Array.Empty<long>(), cancellationToken);
                }, typeof(SysUserGroupMember), typeof(SysUserOrg), typeof(SysRbacAuditLog));
                await _cache.InvalidateUsersAsync(new[] { userId });
                return;
            }
            var extraIds = members.Count > 1
                ? members.Where(m => m.Id != member.Id).Select(m => m.Id).ToList()
                : new List<long>();
            if (member.MemberType == type)
            {
                if (extraIds.Count > 0)
                    await _members.HardDeleteAsync(m => extraIds.Contains(m.Id), cancellationToken);
                return;
            }

            if (type != UserGroupMemberType.Owner)
            {
                var owners = await _db.Queryable<SysUserGroupMember>()
                    .CountAsync(m => m.GroupId == groupId && m.MemberType == UserGroupMemberType.Owner);
                if (owners <= 1) throw new ACLPlugins.Abstractions.Routing.InvalidRequestException(LastOwnerMessage);
            }

            var promoted = type == UserGroupMemberType.Owner ? new[] { userId } : Array.Empty<long>();
            var demoted = type == UserGroupMemberType.Owner ? Array.Empty<long>() : new[] { userId };

            await _uow.ExecuteTransactionAsync(async () =>
            {
                if (type == UserGroupMemberType.Owner && orgId != null)
                    await GrantOrgWhenUnaffiliatedAsync(userId, orgId);
                if (extraIds.Count > 0)
                    await _members.HardDeleteAsync(m => extraIds.Contains(m.Id), cancellationToken);
                member.MemberType = type;
                await _members.UpdateAsync(member, cancellationToken);
                await _audit.RecordGroupOwnersAsync(groupId, promoted, demoted, cancellationToken);
            }, typeof(SysUserGroupMember), typeof(SysUserOrg), typeof(SysRbacAuditLog));
        }
    }
}

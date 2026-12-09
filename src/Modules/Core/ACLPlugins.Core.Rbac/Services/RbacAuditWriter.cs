using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 授权变更审计写入。调用方负责把它放进与业务写入相同的事务里；这里只插入，不做任何更新或删除。
    /// 无差异（added / removed 都为空）时不写行。
    /// </summary>
    public interface IRbacAuditWriter
    {
        Task RecordRolePermissionsAsync(long roleId, IReadOnlyCollection<string> added, IReadOnlyCollection<string> removed, CancellationToken cancellationToken = default);

        Task RecordGroupRolesAsync(long groupId, IReadOnlyCollection<long> addedRoleIds, IReadOnlyCollection<long> removedRoleIds, CancellationToken cancellationToken = default);

        Task RecordGroupMembersAsync(long groupId, IReadOnlyCollection<long> addedUserIds, IReadOnlyCollection<long> removedUserIds, CancellationToken cancellationToken = default);

        /// <summary>组主任免。Target = 用户组，Subject = 用户；Added = 提升为组主，Removed = 取消组主。</summary>
        Task RecordGroupOwnersAsync(long groupId, IReadOnlyCollection<long> promotedUserIds, IReadOnlyCollection<long> demotedUserIds, CancellationToken cancellationToken = default);

        /// <summary>组织成员（UserOrg）或组织管理员（OrgAdmin）变更。Target = 组织，Subject = 用户。</summary>
        Task RecordOrgMembersAsync(RbacAuditChangeType changeType, string orgCode, IReadOnlyCollection<long> addedUserIds, IReadOnlyCollection<long> removedUserIds, CancellationToken cancellationToken = default);
    }

    public sealed class RbacAuditWriter : IRbacAuditWriter
    {
        private const string SystemOperator = "system";

        private readonly ISqlSugarClient _db;
        private readonly IRepository<SysRbacAuditLog> _audit;
        private readonly ICurrentUserService? _currentUser;

        public RbacAuditWriter(ISqlSugarClient db, IRepository<SysRbacAuditLog> audit, ICurrentUserService? currentUser = null)
        {
            _db = db;
            _audit = audit;
            _currentUser = currentUser;
        }

        public async Task RecordRolePermissionsAsync(long roleId, IReadOnlyCollection<string> added, IReadOnlyCollection<string> removed, CancellationToken cancellationToken = default)
        {
            if (added.Count == 0 && removed.Count == 0) return;

            var roles = await RbacNameLookup.RolesAsync(_db, new[] { roleId });
            var codes = added.Concat(removed).ToList();
            var titles = await RbacNameLookup.PermissionTitlesAsync(_db, codes);
            string NameOf(string code) => titles.TryGetValue(code, out var title) ? title : code;
            var rows = BuildRows(
                RbacAuditChangeType.RolePermission,
                roleId,
                Resolve(roles, roleId),
                added.Select(code => new Subject(null, code, NameOf(code))),
                removed.Select(code => new Subject(null, code, NameOf(code))));
            await _audit.InsertManyAsync(rows, cancellationToken);
        }

        public async Task RecordGroupRolesAsync(long groupId, IReadOnlyCollection<long> addedRoleIds, IReadOnlyCollection<long> removedRoleIds, CancellationToken cancellationToken = default)
        {
            if (addedRoleIds.Count == 0 && removedRoleIds.Count == 0) return;

            var groups = await RbacNameLookup.GroupsAsync(_db, new[] { groupId });
            var roles = await RbacNameLookup.RolesAsync(_db, addedRoleIds.Concat(removedRoleIds));
            var rows = BuildRows(
                RbacAuditChangeType.GroupRole,
                groupId,
                Resolve(groups, groupId),
                addedRoleIds.Select(id => ToSubject(roles, id)),
                removedRoleIds.Select(id => ToSubject(roles, id)));
            await _audit.InsertManyAsync(rows, cancellationToken);
        }

        public async Task RecordGroupMembersAsync(long groupId, IReadOnlyCollection<long> addedUserIds, IReadOnlyCollection<long> removedUserIds, CancellationToken cancellationToken = default)
        {
            if (addedUserIds.Count == 0 && removedUserIds.Count == 0) return;

            var groups = await RbacNameLookup.GroupsAsync(_db, new[] { groupId });
            var users = await RbacNameLookup.UsersAsync(_db, addedUserIds.Concat(removedUserIds));
            var rows = BuildRows(
                RbacAuditChangeType.GroupMember,
                groupId,
                Resolve(groups, groupId),
                addedUserIds.Select(id => ToSubject(users, id)),
                removedUserIds.Select(id => ToSubject(users, id)));
            await _audit.InsertManyAsync(rows, cancellationToken);
        }

        public async Task RecordGroupOwnersAsync(long groupId, IReadOnlyCollection<long> promotedUserIds, IReadOnlyCollection<long> demotedUserIds, CancellationToken cancellationToken = default)
        {
            if (promotedUserIds.Count == 0 && demotedUserIds.Count == 0) return;

            var groups = await RbacNameLookup.GroupsAsync(_db, new[] { groupId });
            var users = await RbacNameLookup.UsersAsync(_db, promotedUserIds.Concat(demotedUserIds));
            var rows = BuildRows(
                RbacAuditChangeType.GroupOwner,
                groupId,
                Resolve(groups, groupId),
                promotedUserIds.Select(id => ToSubject(users, id)),
                demotedUserIds.Select(id => ToSubject(users, id)));
            await _audit.InsertManyAsync(rows, cancellationToken);
        }

        public async Task RecordOrgMembersAsync(RbacAuditChangeType changeType, string orgCode, IReadOnlyCollection<long> addedUserIds, IReadOnlyCollection<long> removedUserIds, CancellationToken cancellationToken = default)
        {
            if (addedUserIds.Count == 0 && removedUserIds.Count == 0) return;

            var org = await _db.Queryable<SysOrg>().Where(o => o.OrgCode == orgCode).FirstAsync();
            var users = await RbacNameLookup.UsersAsync(_db, addedUserIds.Concat(removedUserIds));
            var rows = BuildRows(
                changeType,
                org?.Id ?? 0,
                new CodeName(orgCode, org?.OrgName ?? ""),
                addedUserIds.Select(id => ToSubject(users, id)),
                removedUserIds.Select(id => ToSubject(users, id)));
            await _audit.InsertManyAsync(rows, cancellationToken);
        }

        private readonly record struct Subject(long? Id, string Code, string? Name);

        private static CodeName? Resolve(IReadOnlyDictionary<long, CodeName> map, long id)
            => map.TryGetValue(id, out var value) ? value : null;

        private static Subject ToSubject(IReadOnlyDictionary<long, CodeName> map, long id)
            => map.TryGetValue(id, out var value) && !string.IsNullOrEmpty(value.Code)
                ? new Subject(id, value.Code, value.Name)
                : new Subject(id, id.ToString(), null);

        private List<SysRbacAuditLog> BuildRows(
            RbacAuditChangeType changeType,
            long targetId,
            CodeName? target,
            IEnumerable<Subject> added,
            IEnumerable<Subject> removed)
        {
            var batchId = EntityRuntime.IdGenerator?.NewId<long>() ?? DateTime.UtcNow.Ticks;
            var now = DateTime.UtcNow;
            var operatorId = string.IsNullOrWhiteSpace(_currentUser?.UserId) ? SystemOperator : _currentUser!.UserId;
            var operatorName = _currentUser?.UserName;
            var targetCode = string.IsNullOrEmpty(target?.Code) ? targetId.ToString() : target.Value.Code;

            SysRbacAuditLog Row(RbacAuditOperation op, Subject item) => new()
            {
                BatchId = batchId,
                ChangeType = changeType,
                Operation = op,
                TargetId = targetId,
                TargetCode = targetCode,
                TargetName = string.IsNullOrEmpty(target?.Name) ? null : target.Value.Name,
                SubjectId = item.Id,
                SubjectCode = item.Code,
                SubjectName = string.IsNullOrEmpty(item.Name) ? null : item.Name,
                OperatorId = operatorId,
                OperatorName = string.IsNullOrWhiteSpace(operatorName) ? null : operatorName,
                OccurredAt = now
            };

            return added.Select(a => Row(RbacAuditOperation.Added, a))
                .Concat(removed.Select(r => Row(RbacAuditOperation.Removed, r)))
                .ToList();
        }
    }
}

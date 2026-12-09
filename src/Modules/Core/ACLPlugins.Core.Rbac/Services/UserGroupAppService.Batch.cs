using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Commands;
using ACLPlugins.Data;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>用户组摘要，供「用户所属组」「角色被哪些组带上」只读列表使用。</summary>
    public sealed class UserGroupSummary
    {
        public long GroupId { get; init; }
        public string GroupCode { get; init; } = string.Empty;
        public string GroupName { get; init; } = string.Empty;
        public string? OrgId { get; init; }
        public bool IsEnabled { get; init; }
        public int MemberCount { get; init; }
        public int OwnerCount { get; init; }
    }

    public sealed partial class UserGroupAppService
    {
        public async Task<LinkAppendResult> AddMembersBatchAsync(
            long groupId, IEnumerable<long>? userIds, CancellationToken cancellationToken = default)
        {
            var result = new LinkAppendResult();
            var ids = (userIds ?? Array.Empty<long>()).Where(id => id != 0).Distinct().ToList();
            if (ids.Count == 0) return result;

            var group = await LoadGroupAsync(groupId);
            var orgId = NormalizeOrgId(group.OrgId);
            var guard = Guard();
            if (guard != null)
            {
                await guard.EnsureCanManageMembershipAsync(group.OrgId!, false);
                await EnsureGroupRolesAssignableAsync(groupId);
            }
            // 与角色加人同一套：用 IUserPickScope，不用 GetManagedUserIdsAsync() 空列表当 Lookup/保存开关
            var enforceManage = await _pickScope.MustEnforceManageOnSaveAsync();

            var byId = await _db.Queryable<SysUser>()
                .Where(u => ids.Contains(u.Id) && u.IsDeleted == false)
                .ToListAsync();
            var found = byId.ToDictionary(u => u.Id);
            var users = new List<SysUser>();
            foreach (var id in ids)
            {
                if (found.TryGetValue(id, out var user)) users.Add(user);
                else result.Rejected.Add(LinkAppendIssue.Of(id.ToString(), ACLPlugins.Abstractions.Routing.ClientReason.NotFound("用户不存在")));
            }
            if (users.Count == 0)
            {
                return result;
            }

            var candidateIds = users.Select(u => u.Id).ToList();
            var existing = (await _db.Queryable<SysUserGroupMember>()
                    .Where(m => m.GroupId == groupId && candidateIds.Contains(m.UserId))
                    .Select(m => m.UserId)
                    .ToListAsync())
                .ToHashSet();
            var inOrg = orgId == null
                ? null
                : (await _db.Queryable<SysUserOrg>()
                        .Where(o => candidateIds.Contains(o.UserId) && o.OrgId == orgId && o.IsDeleted == false)
                        .Select(o => o.UserId)
                        .ToListAsync())
                    .ToHashSet();
            var withAnyOrg = (await _db.Queryable<SysUserOrg>()
                    .Where(o => candidateIds.Contains(o.UserId) && o.IsDeleted == false)
                    .Select(o => o.UserId)
                    .ToListAsync())
                .ToHashSet();

            var accepted = new List<SysUser>();
            foreach (var user in users)
            {
                ACLPlugins.Abstractions.Routing.ClientReason? reason = !user.IsEnabled ? (ACLPlugins.Abstractions.Routing.ClientReason)"账号已停用"
                    : enforceManage ? await CannotManageAsync(user.Id)
                    : null;
                reason ??= existing.Contains(user.Id) ? ACLPlugins.Abstractions.Routing.ClientReason.Duplicate("已在组内")
                    : inOrg != null && !inOrg.Contains(user.Id) && withAnyOrg.Contains(user.Id) ? (ACLPlugins.Abstractions.Routing.ClientReason)"不属于该用户组的组织"
                    : null;
                if (reason == null) accepted.Add(user);
                else result.Rejected.Add(LinkAppendIssue.Of(user.UserCode, reason));
            }
            if (accepted.Count == 0)
            {
                return result;
            }

            var acceptedIds = accepted.Select(u => u.Id).ToList();
            await _uow.ExecuteTransactionAsync(async () =>
            {
                if (orgId != null)
                {
                    foreach (var userId in acceptedIds)
                    {
                        if (inOrg == null || !inOrg.Contains(userId))
                            await GrantOrgWhenUnaffiliatedAsync(userId, orgId);
                    }
                }
                await _members.InsertManyAsync(
                    acceptedIds.Select(userId => new SysUserGroupMember { GroupId = groupId, UserId = userId }),
                    cancellationToken);
                await _audit.RecordGroupMembersAsync(groupId, acceptedIds, Array.Empty<long>(), cancellationToken);
            }, typeof(SysUserGroupMember), typeof(SysUserOrg), typeof(SysRbacAuditLog));

            await _cache.InvalidateUsersAsync(acceptedIds);
            result.Added.AddRange(accepted.Select(u => new LinkAppendItem(u.Id, u.UserCode, u.UserName)));
            return result;
        }

        public async Task<LinkAppendResult> AssignRolesBatchAsync(long groupId, IEnumerable<long> roleIds, CancellationToken cancellationToken = default)
        {
            var result = new LinkAppendResult();
            var group = await LoadGroupAsync(groupId);
            var guard = Guard();
            if (guard != null) await guard.EnsureCanManageMembershipAsync(group.OrgId!, false);

            var ids = roleIds.Where(id => id != 0).Distinct().ToList();
            if (ids.Count == 0) return result;
            if (_guard != null) await EnsureMembersManagedAsync(groupId);

            var roles = (await _db.Queryable<SysRole>()
                    .Where(r => ids.Contains(r.Id) && r.IsDeleted == false)
                    .ToListAsync())
                .ToDictionary(r => r.Id);
            var existing = (await LoadGroupRoleIdsAsync(groupId));

            var accepted = new List<SysRole>();
            foreach (var id in ids)
            {
                if (!roles.TryGetValue(id, out var role))
                {
                    result.Rejected.Add(LinkAppendIssue.Of(id.ToString(), ACLPlugins.Abstractions.Routing.ClientReason.NotFound("角色不存在")));
                    continue;
                }
                var reason = existing.Contains(id) ? ACLPlugins.Abstractions.Routing.ClientReason.Duplicate("已分配给该组") : !role.IsEnabled ? (ACLPlugins.Abstractions.Routing.ClientReason)"角色已停用"
                    : !await CanAssignAsync(id) ? new ACLPlugins.Abstractions.Routing.ClientReason("超出你自己的权限", ACLPlugins.Abstractions.Routing.KnownErrorCodes.Forbidden) : null;
                if (reason == null) accepted.Add(role);
                else result.Rejected.Add(LinkAppendIssue.Of(role.RoleCode, reason));
            }
            if (accepted.Count == 0) return result;

            var acceptedIds = accepted.Select(r => r.Id).ToList();
            await _uow.ExecuteTransactionAsync(async () =>
            {
                await _groupRoles.InsertManyAsync(
                    acceptedIds.Select(roleId => new SysUserGroupRole { GroupId = groupId, RoleId = roleId }),
                    cancellationToken);
                await _audit.RecordGroupRolesAsync(groupId, acceptedIds, Array.Empty<long>(), cancellationToken);
            }, typeof(SysUserGroupRole), typeof(SysRbacAuditLog));

            await _cache.InvalidateGroupMembersAsync(groupId);
            result.Added.AddRange(accepted.Select(r => new LinkAppendItem(r.Id, r.RoleCode, r.RoleName)));
            return result;
        }

        /// <summary>
        /// 加成员的候选人：启用、未删除；已有组员保留供选择框勾选锁定。
        /// 组织级组列出本组织的人，以及还没有任何登录组织的人。按工号或姓名搜索。
        /// 只返回 Id、工号、姓名、所属组织，不带邮箱电话等其它字段。
        /// </summary>
        public Task<PagedResult<object>> SearchMemberCandidatesAsync(long groupId, string? keyword, int pageIndex, int pageSize, IReadOnlyCollection<long>? selectedIds = null)
            => SearchMemberCandidatesCoreAsync(groupId, null, keyword, pageIndex, pageSize, applyManagedFilter: true, selectedIds: selectedIds);

        public Task<PagedResult<object>> SearchMemberCandidatesByOrgAsync(string orgId, string? keyword, int pageIndex, int pageSize, IReadOnlyCollection<long>? selectedIds = null)
            => SearchMemberCandidatesCoreAsync(0, orgId, keyword, pageIndex, pageSize, applyManagedFilter: true, selectedIds: selectedIds);

        /// <param name="applyManagedFilter">
        /// 管理员路径叠加组织管理范围；组主路径不叠加（组主不是组织管理员，按组主身份放行）。
        /// </param>
        private async Task<PagedResult<object>> SearchMemberCandidatesCoreAsync(
            long groupId, string? orgId, string? keyword, int pageIndex, int pageSize,
            bool applyManagedFilter, bool excludeExistingMembers = false, IReadOnlyCollection<long>? selectedIds = null)
        {
            if (groupId > 0)
            {
                var group = await LoadGroupAsync(groupId);
                orgId = NormalizeOrgId(group.OrgId);
            }
            else
            {
                orgId = NormalizeOrgId(orgId);
                if (orgId == null) throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请先选择所属组织。");
                var guard = Guard();
                if (guard != null) await guard.EnsureCanManageMembershipAsync(orgId, false);
            }

            var query = _db.Queryable<SysUser>()
                .Where(u => u.IsDeleted == false && u.IsEnabled);
            if (orgId != null)
            {
                var org = orgId;
                query = query.Where(u => SqlFunc.Subqueryable<SysUserOrg>()
                        .Where(o => o.UserId == u.Id && o.OrgId == org && o.IsDeleted == false)
                        .Any()
                    || !SqlFunc.Subqueryable<SysUserOrg>()
                        .Where(o => o.UserId == u.Id && o.IsDeleted == false)
                        .Any());
            }
            if (groupId > 0 && excludeExistingMembers && selectedIds == null)
            {
                query = query.Where(u => !SqlFunc.Subqueryable<SysUserGroupMember>()
                    .Where(m => m.GroupId == groupId && m.UserId == u.Id && m.IsDeleted == false)
                    .Any());
            }
            if (selectedIds != null) query = query.Where(u => selectedIds.Contains(u.Id));
            // 与用户数据源 / UserAdminRowFilter 同一套：非组织管理员不收窄，禁止空 IN ()
            var pickable = !applyManagedFilter ? null : await _pickScope.GetPickableUserIdsAsync();
            if (pickable != null)
            {
                var pickableIds = pickable.ToList();
                // 组织管理员可见本组织可管用户及非超管的无组织用户；平台超管不允许由组织管理员拉入组
                query = query.Where(u => pickableIds.Contains(u.Id)
                    || (!u.IsAdmin && !SqlFunc.Subqueryable<SysUserOrg>()
                        .Where(o => o.UserId == u.Id && o.IsDeleted == false)
                        .Any()));
            }
            var kw = keyword?.Trim();
            if (!string.IsNullOrEmpty(kw))
            {
                query = query.Where(u => u.UserCode.Contains(kw) || u.UserName.Contains(kw));
            }

            RefAsync<int> total = 0;
            var page = await query.OrderBy(u => u.UserCode)
                .Select(u => new { u.Id, u.UserCode, u.UserName })
                .ToPageListAsync(Math.Max(1, pageIndex), Math.Clamp(pageSize, 1, 200), total);

            var orgs = await LoadOrgIdsAsync(page.Select(u => u.Id).ToList());
            return new PagedResult<object>
            {
                Items = page.Select(u => (object)new MemberCandidate
                {
                    Id = u.Id,
                    UserCode = u.UserCode,
                    UserName = u.UserName,
                    OrgIds = orgs.TryGetValue(u.Id, out var list) ? string.Join("、", list) : string.Empty
                }).ToList(),
                Total = total.Value,
                PageIndex = pageIndex,
                PageSize = pageSize
            };
        }

        /// <summary>组派角色的候选：启用、未删除、尚未分配给该组的角色，按编码或名称搜索。</summary>
        public async Task<PagedResult<object>> SearchRoleCandidatesAsync(long groupId, string? keyword, int pageIndex, int pageSize, string? orgId = null, IReadOnlyCollection<long>? selectedIds = null)
        {
            // 0 表示尚未保存的用户组；已有组仍用库里的组织，不采用调用方传入的组织。
            string? org;
            if (groupId == 0)
                org = NormalizeOrgId(orgId) ?? _currentUser?.OrgId;
            else
                org = (await LoadGroupAsync(groupId)).OrgId;
            var query = _db.Queryable<SysRole>()
                .Where(r => r.IsDeleted == false && r.IsEnabled && !r.IsAdmin);
            if (selectedIds != null) query = query.Where(r => selectedIds.Contains(r.Id));
            else query = query.Where(r => SqlFunc.Subqueryable<SysUserGroupRole>()
                    .Where(gr => gr.GroupId == groupId && gr.RoleId == r.Id && gr.IsDeleted == false)
                    .NotAny());
            if (!string.IsNullOrWhiteSpace(org))
                query = query.Where(r => SqlFunc.Subqueryable<SysRoleOrg>()
                    .Where(scope => scope.RoleId == r.Id && scope.OrgId == org && !scope.IsDeleted).Any());
            var kw = keyword?.Trim();
            if (!string.IsNullOrEmpty(kw))
            {
                query = query.Where(r => r.RoleCode.Contains(kw) || r.RoleName.Contains(kw));
            }

            RefAsync<int> total = 0;
            var page = await query.OrderBy(r => r.RoleCode)
                .Select(r => new { r.Id, r.RoleCode, r.RoleName, r.Description, r.IsAdmin })
                .ToPageListAsync(Math.Max(1, pageIndex), Math.Clamp(pageSize, 1, 200), total);

            return new PagedResult<object>
            {
                Items = page.Select(r => (object)new RoleCandidate
                {
                    Id = r.Id,
                    RoleCode = r.RoleCode,
                    RoleName = r.RoleName,
                    Description = r.Description,
                    IsAdmin = r.IsAdmin
                }).ToList(),
                Total = total.Value,
                PageIndex = pageIndex,
                PageSize = pageSize
            };
        }

        public async Task<List<UserGroupSummary>> GetGroupsOfUserAsync(long userId)
        {
            var groups = await _db.Queryable<SysUserGroupMember>()
                .InnerJoin<SysUserGroup>((m, g) => m.GroupId == g.Id)
                .Where((m, g) => m.UserId == userId && g.IsDeleted == false)
                .Select((m, g) => g)
                .ToListAsync();
            return await ToSummariesAsync(groups);
        }

        public async Task<List<UserGroupSummary>> GetGroupsWithRoleAsync(long roleId)
        {
            var groups = await _db.Queryable<SysUserGroupRole>()
                .InnerJoin<SysUserGroup>((gr, g) => gr.GroupId == g.Id)
                .Where((gr, g) => gr.RoleId == roleId && g.IsDeleted == false)
                .Select((gr, g) => g)
                .ToListAsync();
            return await ToSummariesAsync(groups);
        }

        private async Task<List<UserGroupSummary>> ToSummariesAsync(List<SysUserGroup> groups)
        {
            var distinct = groups.GroupBy(g => g.Id).Select(g => g.First()).OrderBy(g => g.GroupCode, StringComparer.OrdinalIgnoreCase).ToList();
            var counts = await CountMembersAndRolesAsync(distinct.Select(g => g.Id));
            return distinct.Select(g => new UserGroupSummary
            {
                GroupId = g.Id,
                GroupCode = g.GroupCode,
                GroupName = g.GroupName,
                OrgId = g.OrgId,
                IsEnabled = g.IsEnabled,
                MemberCount = counts[g.Id].Members,
                OwnerCount = counts[g.Id].Owners
            }).ToList();
        }

        private async Task<Dictionary<long, List<string>>> LoadOrgIdsAsync(IReadOnlyCollection<long> userIds)
        {
            if (userIds.Count == 0) return new Dictionary<long, List<string>>();
            var ids = userIds.ToList();
            return (await _db.Queryable<SysUserOrg>()
                    .Where(o => ids.Contains(o.UserId) && o.IsDeleted == false)
                    .Select(o => new { o.UserId, o.OrgId })
                    .ToListAsync())
                .GroupBy(o => o.UserId)
                .ToDictionary(g => g.Key, g => g.Select(o => o.OrgId).Distinct().OrderBy(o => o).ToList());
        }

        /// <summary>成员 Id → 所在组织编码，供候选人等按编码使用。</summary>
        public Task<Dictionary<long, List<string>>> LoadUserOrgIdsAsync(IReadOnlyCollection<long> userIds) => LoadOrgIdsAsync(userIds);

        public async Task<Dictionary<long, string>> LoadUserOrgNamesAsync(IReadOnlyCollection<long> userIds)
        {
            var codes = await LoadOrgIdsAsync(userIds);
            var wanted = codes.Values.SelectMany(v => v).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct().ToList();
            var nameByCode = new Dictionary<string, string>(StringComparer.Ordinal);
            if (wanted.Count > 0)
            {
                var orgs = await _db.Queryable<SysOrg>()
                    .Where(o => wanted.Contains(o.OrgCode) && o.IsDeleted == false)
                    .Select(o => new { o.OrgCode, o.OrgName })
                    .ToListAsync();
                foreach (var org in orgs)
                    nameByCode[org.OrgCode] = string.IsNullOrWhiteSpace(org.OrgName) ? org.OrgCode : org.OrgName;
            }
            return codes.ToDictionary(
                kv => kv.Key,
                kv => string.Join("、", kv.Value.Select(code => nameByCode.TryGetValue(code, out var name) ? name : code)));
        }
    }

    public sealed class MemberCandidate
    {
        public long Id { get; init; }
        public string UserCode { get; init; } = string.Empty;
        public string UserName { get; init; } = string.Empty;
        public string OrgIds { get; init; } = string.Empty;
    }

    public sealed class RoleCandidate
    {
        public long Id { get; init; }
        public string RoleCode { get; init; } = string.Empty;
        public string RoleName { get; init; } = string.Empty;
        public string? Description { get; init; }
        public bool IsAdmin { get; init; }
    }
}

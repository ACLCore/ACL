using ACLPlugins.Abstractions.Routing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Commands;
using ACLPlugins.Data;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 用户组成员与组角色维护。每次调用在一个事务里写业务行和审计，提交后失效受影响用户的权限缓存。
    /// 页面保存钩子复用这里的校验方法。
    /// </summary>
    public interface IUserGroupAppService
    {
        /// <summary>加入成员，已在组内的忽略。返回实际新增人数。</summary>
        Task<int> AddMembersAsync(long groupId, IEnumerable<long> userIds, CancellationToken cancellationToken = default);

        /// <summary>移出成员，不在组内的忽略。返回实际移出人数。</summary>
        Task<int> RemoveMembersAsync(long groupId, IEnumerable<long> userIds, CancellationToken cancellationToken = default);

        /// <summary>给组分配角色，已分配的忽略。返回实际新增数。</summary>
        Task<int> AssignRolesAsync(long groupId, IEnumerable<long> roleIds, CancellationToken cancellationToken = default);

        /// <summary>收回组角色，未分配的忽略。返回实际移除数。</summary>
        Task<int> RemoveRolesAsync(long groupId, IEnumerable<long> roleIds, CancellationToken cancellationToken = default);

        /// <summary>已属于其他组织、但不属于本组组织的用户不能加入。还没有任何组织的用户可以加入，写入时补上本组组织。</summary>
        Task EnsureCanAddMemberAsync(long groupId, long userId);

        /// <summary>把组改成组织级（或换组织）前，现有成员必须都属于该组织。</summary>
        Task EnsureMembersFitOrgAsync(long groupId, string? orgId);

        Task EnsureRoleAssignableAsync(long groupId, long roleId);

        /// <summary>
        /// 删除组会硬删全部成员关系。组里有操作人数据范围外的成员时整体拒绝，
        /// 避免只删一部分、留下挂在已删除组下的成员。不限组织的操作人不受影响。
        /// </summary>
        Task EnsureCanDeleteGroupAsync(long groupId);

        /// <summary>
        /// 批量加成员。不合规的逐条列出原因，其余在一个事务里加入，
        /// 同一批次写审计、一次性失效受影响用户的权限缓存。组织校验在这里做，不依赖前端过滤。
        /// </summary>
        Task<LinkAppendResult> AddMembersBatchAsync(long groupId, IEnumerable<long>? userIds, CancellationToken cancellationToken = default);

        /// <summary>批量组派角色：不存在、已停用、已分配的逐条列出，其余一个事务、同一批次审计、失效组内成员缓存。</summary>
        Task<LinkAppendResult> AssignRolesBatchAsync(long groupId, IEnumerable<long> roleIds, CancellationToken cancellationToken = default);

        Task<PagedResult<object>> SearchMemberCandidatesAsync(long groupId, string? keyword, int pageIndex, int pageSize, IReadOnlyCollection<long>? selectedIds = null);

        /// <summary>用户组还没保存时按表单上的组织选人。已在本地子表里的人由前端排除。</summary>
        Task<PagedResult<object>> SearchMemberCandidatesByOrgAsync(string orgId, string? keyword, int pageIndex, int pageSize, IReadOnlyCollection<long>? selectedIds = null);

        Task<PagedResult<object>> SearchRoleCandidatesAsync(long groupId, string? keyword, int pageIndex, int pageSize, string? orgId = null, IReadOnlyCollection<long>? selectedIds = null);

        Task<List<UserGroupSummary>> GetGroupsOfUserAsync(long userId);

        Task<List<UserGroupSummary>> GetGroupsWithRoleAsync(long roleId);

        Task<Dictionary<long, (int Members, int Roles, int Owners)>> CountMembersAndRolesAsync(IEnumerable<long> groupIds);

        /// <summary>指定数据范围的节点名称摘要，未选节点的组不返回条目。</summary>
        Task<Dictionary<long, GroupScopeSummary>> LoadScopeNamesAsync(IEnumerable<long> groupIds);

        Task<Dictionary<long, List<string>>> LoadUserOrgIdsAsync(IReadOnlyCollection<long> userIds);

        /// <summary>成员列表「所属组织」：组织名称，顿号分隔。没有名称时退回编码。</summary>
        Task<Dictionary<long, string>> LoadUserOrgNamesAsync(IReadOnlyCollection<long> userIds);

        /// <summary>
        /// 管理员设置成员类型，按组织管理范围校验。
        /// 设为组长时若人还不在组里，会先按加人规则写入再设置组长。
        /// 取消最后一名组长一律拒绝。
        /// </summary>
        Task SetMemberTypeAsync(long groupId, long userId, UserGroupMemberType type, CancellationToken cancellationToken = default);
    }

    public sealed partial class UserGroupAppService : IUserGroupAppService
    {
        private readonly IClientErrorMapper? _errorMapper;
        private readonly ISqlSugarClient _db;
        private readonly IRepository<SysUserGroupMember> _members;
        private readonly IRepository<SysUserGroupRole> _groupRoles;
        private readonly IRbacAuditWriter _audit;
        private readonly IPermissionCacheInvalidator _cache;
        private readonly IUnitOfWorkManager _uow;
        private readonly IOrgMembershipGuard? _guard;
        private readonly ICurrentUserService? _currentUser;
        private readonly IUserPickScope _pickScope;
        private readonly IServiceProvider? _services;

        public UserGroupAppService(
            ISqlSugarClient db,
            IRepository<SysUserGroupMember> members,
            IRepository<SysUserGroupRole> groupRoles,
            IRbacAuditWriter audit,
            IPermissionCacheInvalidator cache,
            IUnitOfWorkManager uow,
            IOrgMembershipGuard? guard = null,
            ICurrentUserService? currentUser = null,
            IClientErrorMapper? errorMapper = null,
            IUserPickScope? pickScope = null,
            IServiceProvider? services = null)
        {
            _errorMapper = errorMapper;
            _guard = guard;
            _currentUser = currentUser;
            _pickScope = pickScope ?? new UserPickScope(guard, currentUser);
            _services = services;
            _db = db;
            _members = members;
            _groupRoles = groupRoles;
            _audit = audit;
            _cache = cache;
            _uow = uow;
        }

        public static string? NormalizeOrgId(string? orgId)
            => string.IsNullOrWhiteSpace(orgId) ? null : orgId.Trim();

        public async Task<int> AddMembersAsync(long groupId, IEnumerable<long> userIds, CancellationToken cancellationToken = default)
        {
            var requested = userIds.Where(id => id != 0).Distinct().ToList();
            if (requested.Count == 0) return 0;

            var existing = await LoadMemberUserIdsAsync(groupId);
            var toAdd = requested.Where(id => !existing.Contains(id)).ToList();
            if (toAdd.Count == 0) return 0;

            foreach (var userId in toAdd)
            {
                await EnsureCanAddMemberAsync(groupId, userId);
            }

            await _uow.ExecuteTransactionAsync(async () =>
            {
                var orgId = NormalizeOrgId((await LoadGroupAsync(groupId)).OrgId);
                if (orgId != null)
                {
                    foreach (var userId in toAdd)
                        await GrantOrgWhenUnaffiliatedAsync(userId, orgId);
                }
                await _members.InsertManyAsync(
                    toAdd.Select(userId => new SysUserGroupMember { GroupId = groupId, UserId = userId }),
                    cancellationToken);
                await _audit.RecordGroupMembersAsync(groupId, toAdd, Array.Empty<long>(), cancellationToken);
            }, typeof(SysUserGroupMember), typeof(SysUserOrg), typeof(SysRbacAuditLog));

            await _cache.InvalidateUsersAsync(toAdd);
            return toAdd.Count;
        }

        public async Task<int> RemoveMembersAsync(long groupId, IEnumerable<long> userIds, CancellationToken cancellationToken = default)
        {
            await EnsureCanManageGroupAsync(groupId);
            var requested = userIds.Distinct().ToList();
            if (requested.Count == 0) return 0;

            var existing = await LoadMemberUserIdsAsync(groupId);
            var toRemove = requested.Where(existing.Contains).ToList();
            if (toRemove.Count == 0) return 0;

            await _uow.ExecuteTransactionAsync(async () =>
            {
                await _members.HardDeleteAsync(m => m.GroupId == groupId && toRemove.Contains(m.UserId), cancellationToken);
                await _audit.RecordGroupMembersAsync(groupId, Array.Empty<long>(), toRemove, cancellationToken);
            }, typeof(SysUserGroupMember), typeof(SysRbacAuditLog));

            await _cache.InvalidateUsersAsync(toRemove);
            return toRemove.Count;
        }

        public async Task<int> AssignRolesAsync(long groupId, IEnumerable<long> roleIds, CancellationToken cancellationToken = default)
        {
            var requested = roleIds.Where(id => id != 0).Distinct().ToList();
            if (requested.Count == 0) return 0;

            var existing = await LoadGroupRoleIdsAsync(groupId);
            var toAdd = requested.Where(id => !existing.Contains(id)).ToList();
            if (toAdd.Count == 0) return 0;

            foreach (var roleId in toAdd)
            {
                await EnsureRoleAssignableAsync(groupId, roleId);
            }

            await _uow.ExecuteTransactionAsync(async () =>
            {
                await _groupRoles.InsertManyAsync(
                    toAdd.Select(roleId => new SysUserGroupRole { GroupId = groupId, RoleId = roleId }),
                    cancellationToken);
                await _audit.RecordGroupRolesAsync(groupId, toAdd, Array.Empty<long>(), cancellationToken);
            }, typeof(SysUserGroupRole), typeof(SysRbacAuditLog));

            await _cache.InvalidateGroupMembersAsync(groupId);
            return toAdd.Count;
        }

        public async Task<int> RemoveRolesAsync(long groupId, IEnumerable<long> roleIds, CancellationToken cancellationToken = default)
        {
            await EnsureCanManageGroupAsync(groupId);
            var requested = roleIds.Distinct().ToList();
            if (requested.Count == 0) return 0;

            var existing = await LoadGroupRoleIdsAsync(groupId);
            var toRemove = requested.Where(existing.Contains).ToList();
            if (toRemove.Count == 0) return 0;

            await _uow.ExecuteTransactionAsync(async () =>
            {
                await _groupRoles.HardDeleteAsync(r => r.GroupId == groupId && toRemove.Contains(r.RoleId), cancellationToken);
                await _audit.RecordGroupRolesAsync(groupId, Array.Empty<long>(), toRemove, cancellationToken);
            }, typeof(SysUserGroupRole), typeof(SysRbacAuditLog));

            await _cache.InvalidateGroupMembersAsync(groupId);
            return toRemove.Count;
        }

        public async Task EnsureCanAddMemberAsync(long groupId, long userId)
        {
            if (userId == 0) throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择要加入用户组的用户");
            var group = await LoadGroupAsync(groupId);

            var user = await _db.Queryable<SysUser>()
                .Where(u => u.Id == userId && u.IsDeleted == false)
                .FirstAsync();
            if (user == null)
            {
                throw new ACLPlugins.Abstractions.Routing.NotFoundException("用户不存在");
            }

            // 进组就拿到组上的角色：人要在自己范围内，组上的角色也要是自己能分配的
            var guard = Guard();
            if (guard != null)
            {
                await guard.EnsureCanManageMembershipAsync(group.OrgId!, false);
                await guard.EnsureCanEditMembershipsOfAsync(userId);
                await EnsureGroupRolesAssignableAsync(groupId);
            }

            var orgId = NormalizeOrgId(group.OrgId);
            if (orgId == null) throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("用户组必须属于一个登录组织。");

            if (!await BelongsToOrgAsync(userId, orgId) && await HasAnyOrgAsync(userId))
            {
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException(
                    "用户不属于该组织，不能加入组织级用户组");
            }
        }

        /// <summary>还没有任何登录组织的用户，加入时补上本组组织并设为默认。</summary>
        private async Task GrantOrgWhenUnaffiliatedAsync(long userId, string orgId)
        {
            if (await HasAnyOrgAsync(userId)) return;
            if (_services == null)
                throw new InvalidOperationException("用户组服务缺少依赖，无法为没有组织的用户补上所属组织。");
            await UserOrgAffiliation.GrantWhenUnaffiliatedAsync(_services, userId, new[] { orgId });
        }

        public async Task EnsureMembersFitOrgAsync(long groupId, string? orgId)
        {
            var normalized = NormalizeOrgId(orgId);
            if (normalized == null) return;

            var memberIds = (await LoadMemberUserIdsAsync(groupId)).ToList();
            if (memberIds.Count == 0) return;

            var inOrg = (await _db.Queryable<SysUserOrg>()
                    .Where(o => memberIds.Contains(o.UserId) && o.OrgId == normalized && o.IsDeleted == false)
                    .Select(o => o.UserId)
                    .ToListAsync())
                .ToHashSet();
            var outsiderIds = memberIds.Where(id => !inOrg.Contains(id)).ToList();
            if (outsiderIds.Count == 0) return;

            var codes = await _db.Queryable<SysUser>()
                .Where(u => outsiderIds.Contains(u.Id))
                .Select(u => u.UserCode)
                .ToListAsync();
            var outsiders = outsiderIds.Count == codes.Count
                ? codes
                : outsiderIds.Select(id => id.ToString()).ToList();

            if (outsiders.Count > 0)
            {
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException(
                    $"以下成员不属于组织 [{normalized}]，请先移出后再修改所属组织：{string.Join("、", outsiders.Take(10))}"
                    + (outsiders.Count > 10 ? $" 等 {outsiders.Count} 人" : string.Empty));
            }
        }

        public async Task EnsureRoleAssignableAsync(long groupId, long roleId)
        {
            if (roleId == 0) throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择要分配给用户组的角色");
            var group = await LoadGroupAsync(groupId);
            if (_guard != null) await _guard.EnsureCanManageMembershipAsync(group.OrgId!, false);
            var role = await _db.Queryable<SysRole>()
                .Where(r => r.Id == roleId && r.IsDeleted == false && r.IsEnabled && !r.IsAdmin)
                .FirstAsync();
            if (role == null || !await SysRoleOrganizations.AppliesToOrgAsync(_db, role, NormalizeOrgId(group.OrgId), includeGlobal: false))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("用户组只能分配包含本组织的角色。");
            var guard = Guard();
            if (guard != null)
            {
                await guard.EnsureCanAssignRoleAsync(roleId);
                await EnsureMembersManagedAsync(groupId);
            }
        }

        public async Task EnsureCanDeleteGroupAsync(long groupId)
        {
            await EnsureCanManageGroupAsync(groupId);
            var guard = Guard();
            if (guard == null) return;
            var managed = await guard.GetManagedUserIdsAsync();
            if (managed == null) return;
            var inScope = managed as ISet<long> ?? managed.ToHashSet();
            var memberIds = await LoadMemberUserIdsAsync(groupId);
            if (memberIds.Any(id => !inScope.Contains(id)))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("用户组里有不在你数据范围内的成员，不能删除这个用户组。");
        }

        // 给组加角色等于给组里每个人加角色，组里不能有操作人管不到的人
        private async Task EnsureMembersManagedAsync(long groupId)
        {
            var managed = await _guard!.GetManagedUserIdsAsync();
            if (managed == null) return;
            foreach (var id in await LoadMemberUserIdsAsync(groupId))
            {
                if (!managed.Contains(id) || await CannotManageAsync(id) != null)
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("用户组里有你管理范围以外的成员，不能给这个组分配角色。");
            }
        }

        // 组织内授权不修改共享账号：允许成员同时属于其他组织，仍拦截自己和超级管理员。
        private async Task<ACLPlugins.Abstractions.Routing.ClientReason?> CannotManageAsync(long userId)
        {
            try { await _guard!.EnsureCanEditMembershipsOfAsync(userId); return null; }
            catch (System.Exception ex) when (ex is ACLPlugins.Abstractions.Routing.AppException or System.InvalidOperationException) { return _errorMapper.ReasonFor(ex, null, "UserGroupAppService"); }
        }

        private async Task<bool> CanAssignAsync(long roleId)
        {
            if (!await _db.Queryable<SysRole>().AnyAsync(x => x.Id == roleId && x.IsEnabled && !x.IsAdmin && !x.IsDeleted)) return false;
            var guard = Guard();
            if (guard == null) return true;
            try { await guard.EnsureCanAssignRoleAsync(roleId); return true; }
            catch (Exception ex) when (ex is AppException or InvalidOperationException) { return false; }
        }

        private async Task EnsureGroupRolesAssignableAsync(long groupId)
        {
            foreach (var roleId in await LoadGroupRoleIdsAsync(groupId))
                await _guard!.EnsureCanAssignRoleAsync(roleId);
        }

        /// <summary>取不到守卫时只放行全局管理员，其余一律拒绝（不能因为少注册一个服务就不查范围）。</summary>
        private IOrgMembershipGuard? Guard() => OrgMembershipGuards.Require(_guard, _currentUser);

        private long? _me;

        /// <summary>当前登录用户的 SysUser.Id（登录态里放的是 UserCode）。</summary>
        private async Task<long> CurrentUserIdAsync()
            => _me ??= await RbacCurrentUser.ResolveIdAsync(_db, _currentUser);

        private async Task EnsureCanManageGroupAsync(long groupId)
        {
            var group = await LoadGroupAsync(groupId);
            var guard = Guard();
            if (guard != null) await guard.EnsureCanManageMembershipAsync(group.OrgId!, false);
        }

        private async Task<SysUserGroup> LoadGroupAsync(long groupId)
        {
            var group = await _db.Queryable<SysUserGroup>()
                .Where(g => g.Id == groupId && g.IsDeleted == false)
                .FirstAsync();
            if (group == null) throw new ACLPlugins.Abstractions.Routing.NotFoundException("用户组不存在");
            if (string.IsNullOrWhiteSpace(group.OrgId) || OrganizationScopeNodes.Eligible(await _db.Queryable<SysOrg>().ToListAsync(), group.OrgId).Count == 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("用户组必须属于有效的登录组织。");
            if (_currentUser != null && !_currentUser.IsAdmin && group.OrgId != _currentUser.OrgId)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("请先切换到用户组所属组织。");
            return group;
        }

        // 用户必须有目标登录组织的成员关系。
        private async Task<bool> BelongsToOrgAsync(long userId, string orgId)
        {
            return await _db.Queryable<SysUserOrg>()
                .AnyAsync(o => o.UserId == userId && o.OrgId == orgId && o.IsDeleted == false);
        }

        private Task<bool> HasAnyOrgAsync(long userId)
            => _db.Queryable<SysUserOrg>().AnyAsync(o => o.UserId == userId && o.IsDeleted == false);

        private async Task<HashSet<long>> LoadMemberUserIdsAsync(long groupId)
            => (await _db.Queryable<SysUserGroupMember>()
                    .Where(m => m.GroupId == groupId)
                    .Select(m => m.UserId)
                    .ToListAsync())
                .ToHashSet();

        private async Task<HashSet<long>> LoadGroupRoleIdsAsync(long groupId)
            => (await _db.Queryable<SysUserGroupRole>()
                    .Where(r => r.GroupId == groupId)
                    .Select(r => r.RoleId)
                    .ToListAsync())
                .ToHashSet();
    }
}

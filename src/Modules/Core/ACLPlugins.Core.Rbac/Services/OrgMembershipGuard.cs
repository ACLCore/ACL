using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Data;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 组织管理员范围检查。范围 = 当前用户 IsOrgAdmin 的节点及全部下级；全局管理员不受限；
    /// 不是任何节点的组织管理员就什么用户都管不了（默认拒绝）。
    /// </summary>
    public sealed class OrgMembershipGuard : IOrgMembershipGuard
    {
        private readonly ISqlSugarClient _db;
        private readonly ICurrentUserService? _currentUser;
        private readonly IUserService? _users;
        private bool? _unrestricted;
        private List<string>? _managed;
        private List<string>? _roots;

        public OrgMembershipGuard(ISqlSugarClient db, ICurrentUserService? currentUser, IUserService? users = null)
        {
            _db = db;
            _currentUser = currentUser;
            _users = users;
        }

        private (string?, string?, long, object?) _context;
        private async Task<bool> IsUnrestrictedAsync()
        {
            var key = (_currentUser?.UserId, _currentUser?.OrgId,
                AuthorizationChanges.Generation, AuthorizationOperation.Current);
            if (_context != key)
            {
                _context = key;
                _unrestricted = null;
                _managed = null;
                _roots = null;
                _me = null;
            }
            if (_unrestricted.HasValue) return _unrestricted.Value;
            _unrestricted = _currentUser != null && await _currentUser.IsUnrestrictedAsync();
            return _unrestricted.Value;
        }

        private long? _me;

        /// <summary>当前登录用户的 SysUser.Id。登录态里放的是 UserCode，所以按账号或数字 Id 查一次。</summary>
        private async Task<long> CurrentUserIdAsync()
            => _me ??= await RbacCurrentUser.ResolveIdAsync(_db, _currentUser);

        public async Task<IReadOnlyCollection<string>?> GetManagedOrgCodesAsync()
        {
            if (await IsUnrestrictedAsync()) return null;
            if (_managed != null) return _managed;

            var me = await CurrentUserIdAsync();
            _roots = me == 0
                ? new List<string>()
                : await _db.Queryable<SysUserOrg>()
                    .Where(l => l.UserId == me && l.IsOrgAdmin && l.OrgId == _currentUser!.OrgId && l.IsDeleted == false)
                    .Select(l => l.OrgId)
                    .ToListAsync();
            _managed = _roots.Count == 0 ? new List<string>() : await SysOrgTreeRules.DescendantCodesAsync(_db, _roots);
            if (!string.IsNullOrEmpty(_currentUser?.OrgId))
            {
                var sessionNodes = OrganizationScopeNodes.Eligible(await _db.Queryable<SysOrg>().Where(x => !x.IsDeleted).ToListAsync(), _currentUser.OrgId);
                _managed = _managed.Intersect(sessionNodes, StringComparer.Ordinal).ToList();
            }
            return _managed;
        }

        public async Task<IReadOnlyCollection<long>?> GetManagedUserIdsAsync()
        {
            var codes = await GetManagedOrgCodesAsync();
            if (codes == null) return null;
            if (codes.Count == 0) return Array.Empty<long>();
            var list = codes.ToList();
            return await _db.Queryable<SysUserOrg>()
                .Where(l => list.Contains(l.OrgId) && l.IsDeleted == false)
                .Select(l => l.UserId)
                .Distinct()
                .ToListAsync();
        }

        public async Task<IReadOnlyCollection<long>> GetSessionUserIdsAsync()
        {
            var org = _currentUser?.OrgId;
            var me = await CurrentUserIdAsync();
            if (me == 0 || string.IsNullOrWhiteSpace(org)) return Array.Empty<long>();
            var nodes = await _db.Queryable<SysOrg>().Where(x => !x.IsDeleted).ToListAsync();
            if (OrganizationScopeNodes.Eligible(nodes, org).Count == 0 ||
                !await _db.Queryable<SysUserOrg>().AnyAsync(x => x.UserId == me && x.OrgId == org && !x.IsDeleted))
                return Array.Empty<long>();
            return await _db.Queryable<SysUserOrg>().Where(x => x.OrgId == org && !x.IsDeleted)
                .Select(x => x.UserId).Distinct().ToListAsync();
        }

        public async Task EnsureCanCreateUserAsync(IReadOnlyCollection<string> orgCodes, bool isAdmin)
        {
            var managed = await GetManagedOrgCodesAsync();
            if (managed == null) return;
            if (isAdmin)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有全局管理员能创建超级管理员账号。");
            if (orgCodes.Count == 0)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("组织管理员新建用户时必须在“所属组织”里至少选一个自己管理的组织。批量保存和导入不能新建用户。");
            var outside = orgCodes.Where(c => !managed.Contains(c, StringComparer.Ordinal)).ToList();
            if (outside.Count > 0)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException($"组织「{string.Join("、", outside)}」不在你的管理范围内。");
        }

        public async Task EnsureCanManageUserAsync(long userId)
        {
            var managed = await GetManagedOrgCodesAsync();
            if (managed == null) return;
            if (userId == await CurrentUserIdAsync())
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("组织管理员不能修改自己的账号、角色和组织。");
            var user = await _db.Queryable<SysUser>().Where(u => u.Id == userId).FirstAsync();
            if (user != null && user.IsAdmin)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("不能修改超级管理员账号。");
            var orgs = await _db.Queryable<SysUserOrg>()
                .Where(l => l.UserId == userId && l.IsDeleted == false)
                .Select(l => l.OrgId)
                .ToListAsync();
            if (orgs.Count == 0 || orgs.Any(c => !managed.Contains(c, StringComparer.Ordinal)))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("这个用户有不在你管理范围内的组织，你只能调整他在你范围内的所属组织。");
        }

        public async Task EnsureCanEditMembershipsOfAsync(long userId)
        {
            if (userId <= 0) return;
            var managed = await GetManagedOrgCodesAsync();
            if (managed == null) return;
            if (userId == await CurrentUserIdAsync())
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("组织管理员不能修改自己的组织。");
            var user = await _db.Queryable<SysUser>().Where(u => u.Id == userId).FirstAsync();
            if (user != null && user.IsAdmin)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("不能修改超级管理员账号。");
        }

        public async Task EnsureCanManageMembershipAsync(string orgCode, bool touchesOrgAdmin)
        {
            var managed = await GetManagedOrgCodesAsync();
            if (managed == null) return;
            if (touchesOrgAdmin)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有全局管理员能任命或撤销组织管理员。");
            if (!managed.Contains(orgCode ?? "", StringComparer.Ordinal))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException($"组织「{orgCode}」不在你的管理范围内。");
        }

        public async Task EnsureCanAssignRoleAsync(long roleId)
        {
            if (await IsUnrestrictedAsync()) return;
            var role = await _db.Queryable<SysRole>().Where(r => r.Id == roleId).FirstAsync();
            if (role == null)
                throw new ACLPlugins.Abstractions.Routing.NotFoundException("角色不存在。");
            if (role.IsAdmin)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException($"只有全局管理员能分配管理员角色「{role.RoleCode}」。");
            var roleOrgs = await SysRoleOrganizations.GetOrgCodesAsync(_db, role.Id);
            if (roleOrgs.Contains(IHasOrg.Global, StringComparer.Ordinal))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有平台管理员能分配全局角色。");
            var managedOrgs = await GetManagedOrgCodesAsync();
            if (managedOrgs != null && roleOrgs.Any(org => !managedOrgs.Contains(org, StringComparer.Ordinal)))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException($"角色「{role.RoleCode}」包含你管理范围外的组织。");
            var codes = await _db.Queryable<SysPermGrant>()
                .Where(g => g.RoleId == roleId && g.IsDeleted == false)
                .Select(g => g.PermissionCode)
                .ToListAsync();
            if (codes.Count == 0) return;
            var granted = _currentUser == null
                ? new HashSet<string>()
                : await _currentUser.GetGrantedPermissionsAsync();
            var beyond = codes.Where(c => !PermissionCodes.GrantedContains(granted, c)).ToList();
            if (beyond.Count > 0)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException($"角色「{role.RoleCode}」包含你自己没有的权限，不能分配。");
        }

        public async Task EnsureCanManageOrgAsync(long nodeId, long oldParentId, long newParentId)
        {
            var managed = await GetManagedOrgCodesAsync();
            if (managed == null) return;
            var ids = new[] { nodeId, oldParentId, newParentId }.Where(i => i > 0).Distinct().ToList();
            var rows = await _db.Queryable<SysOrg>().Where(o => ids.Contains(o.Id)).ToListAsync();
            var node = rows.FirstOrDefault(o => o.Id == nodeId);
            if (node != null && (_roots ?? new List<string>()).Contains(node.OrgCode, StringComparer.Ordinal))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException($"不能修改、移动或删除你被授权的组织「{node.OrgCode}」。");
            foreach (var id in new[] { oldParentId, newParentId }.Where(i => i > 0))
            {
                var parent = rows.FirstOrDefault(o => o.Id == id);
                if (parent == null || !managed.Contains(parent.OrgCode, StringComparer.Ordinal))
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("上级组织不在你的管理范围内。");
            }
            if (newParentId <= 0 || (node != null && !managed.Contains(node.OrgCode, StringComparer.Ordinal)))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("组织管理员只能在自己管理的组织下面增改组织。");
        }

        public async Task RecordMembershipChangeAsync(long userId, string? removedOrgId, bool removedWasOrgAdmin, string? addedOrgId, bool addedIsOrgAdmin, bool kick)
        {
            var audit = new RbacAuditWriter(_db, new AppendOnlyRepository<SysRbacAuditLog>(_db, _currentUser), _currentUser);
            var me = new[] { userId };
            var none = Array.Empty<long>();
            var orgChanged = !string.Equals(removedOrgId, addedOrgId, StringComparison.Ordinal);

            if (orgChanged && !string.IsNullOrEmpty(removedOrgId))
                await audit.RecordOrgMembersAsync(RbacAuditChangeType.UserOrg, removedOrgId, none, me);
            if (orgChanged && !string.IsNullOrEmpty(addedOrgId))
                await audit.RecordOrgMembersAsync(RbacAuditChangeType.UserOrg, addedOrgId, me, none);
            if (removedWasOrgAdmin && !string.IsNullOrEmpty(removedOrgId) && (orgChanged || !addedIsOrgAdmin))
                await audit.RecordOrgMembersAsync(RbacAuditChangeType.OrgAdmin, removedOrgId, none, me);
            if (addedIsOrgAdmin && !string.IsNullOrEmpty(addedOrgId) && (orgChanged || !removedWasOrgAdmin))
                await audit.RecordOrgMembersAsync(RbacAuditChangeType.OrgAdmin, addedOrgId, me, none);

            var cache = new PermissionCacheInvalidator(_db);
            if (kick)
                await OrgSessionKicker.KickUsersAsync(_db, cache, me, _users);
            else
                await cache.InvalidateUsersAsync(me);
        }
    }
}

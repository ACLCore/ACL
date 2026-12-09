using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Security;
using ACLPlugins.Abstractions.Security;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    /// <summary>
    /// 当前用户与 RBAC 权限。无身份失败关闭；身份来自 JWT claims。
    /// 有效角色见 <see cref="EffectiveRoleQuery"/>（直接角色 ∪ 启用用户组的角色）。
    /// </summary>
    public class CurrentUserService : ICurrentUserService
    {
        private readonly ISqlSugarClient _db;
        private readonly IPermissionImplications _implications;
        private readonly ICurrentPrincipalAccessor? _principalAccessor;
        private static readonly ConcurrentDictionary<string, (DateTime ExpireAt, HashSet<string> Perms)> _permCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);

        /// <summary>
        /// 失效后这段时间内不回写缓存。页面保存钩子在事务提交前就会失效缓存；服务在提交后失效时，
        /// 失效前已开始的读取也可能随后写回。两种情况下读到的都是旧授权，不回写才不会把它再缓存 10 分钟。
        /// </summary>
        internal static TimeSpan InvalidationGuardWindow { get; set; } = TimeSpan.FromSeconds(30);
        private static readonly ConcurrentDictionary<string, DateTime> _noCacheUntil = new(StringComparer.OrdinalIgnoreCase);
        private static long _noCacheAllUntilTicks;

        private string? _explicitUserId;
        private string? _explicitUserName;
        private string? _explicitOrgId;
        private string? _explicitEnterpriseId;
        private string? _explicitNodeCode;
        private string? _explicitNodeType;
        private bool? _isAdminOverride;

        public CurrentUserService(ISqlSugarClient db, ICurrentPrincipalAccessor? principalAccessor = null, IPermissionImplications? implications = null)
        {
            _db = db;
            _principalAccessor = principalAccessor;
            _implications = implications ?? new PermissionImplications();
        }

        private ClaimsPrincipal? ClaimsUser => _principalAccessor?.Principal;

        public string UserId
        {
            get
            {
                if (!string.IsNullOrEmpty(_explicitUserId)) return _explicitUserId;
                var claimUid = ClaimsUser?.FindFirst("UserCode")?.Value
                            ?? ClaimsUser?.FindFirst(ClaimTypes.Name)?.Value
                            ?? ClaimsUser?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                return claimUid ?? string.Empty;
            }
            set => _explicitUserId = value;
        }

        public string UserName
        {
            get
            {
                if (!string.IsNullOrEmpty(_explicitUserName)) return _explicitUserName;
                return ClaimsUser?.FindFirst("UserName")?.Value
                    ?? ClaimsUser?.FindFirst(ClaimTypes.Name)?.Value
                    ?? string.Empty;
            }
            set => _explicitUserName = value;
        }

        public string? OrgId
        {
            get
            {
                if (!string.IsNullOrEmpty(_explicitOrgId)) return _explicitOrgId;
                var claimOrg = ClaimsUser?.FindFirst(JwtAuthDefaults.OrgIdClaim)?.Value;
                if (!string.IsNullOrWhiteSpace(claimOrg)) return claimOrg.Trim();
                return null;
            }
            set => _explicitOrgId = value;
        }

        public string? EnterpriseId
        {
            get
            {
                if (!string.IsNullOrEmpty(_explicitEnterpriseId)) return _explicitEnterpriseId;
                var claim = ClaimsUser?.FindFirst(JwtAuthDefaults.EnterpriseIdClaim)?.Value;
                if (!string.IsNullOrWhiteSpace(claim)) return claim.Trim();
                return null;
            }
            set => _explicitEnterpriseId = value;
        }

        public string? NodeCode
        {
            get
            {
                if (!string.IsNullOrEmpty(_explicitNodeCode)) return _explicitNodeCode;
                var claim = ClaimsUser?.FindFirst(JwtAuthDefaults.NodeCodeClaim)?.Value;
                return string.IsNullOrWhiteSpace(claim) ? null : claim.Trim();
            }
            set => _explicitNodeCode = value;
        }

        public string? NodeType
        {
            get
            {
                if (!string.IsNullOrEmpty(_explicitNodeType)) return _explicitNodeType;
                var claim = ClaimsUser?.FindFirst(JwtAuthDefaults.NodeTypeClaim)?.Value;
                return string.IsNullOrWhiteSpace(claim) ? null : claim.Trim();
            }
            set => _explicitNodeType = value;
        }

        public bool IsAdmin
        {
            get
            {
                if (_isAdminOverride.HasValue) return _isAdminOverride.Value;
                var claimAdmin = ClaimsUser?.FindFirst("IsAdmin")?.Value;
                if (bool.TryParse(claimAdmin, out var b)) return b;
                return false;
            }
            set => _isAdminOverride = value;
        }

        /// <summary>
        /// 使本进程内的权限缓存失效。多实例部署时其它节点仍可能持有旧缓存至过期。
        /// </summary>
        public static void InvalidateCache(string? userId = null)
        {
            AuthorizationChanges.Notify(); // 进程内所有请求级快照作废（含 Blazor 页面会话这类长作用域）
            var guardUntil = DateTime.UtcNow.Add(InvalidationGuardWindow);
            if (string.IsNullOrEmpty(userId))
            {
                Interlocked.Exchange(ref _noCacheAllUntilTicks, guardUntil.Ticks);
                _permCache.Clear();
            }
            else
            {
                if (_noCacheUntil.Count >= GuardPruneThreshold) PruneExpiredGuards();
                _noCacheUntil[userId] = guardUntil;
                foreach (var key in _permCache.Keys.Where(k => k.StartsWith(userId + "\u001f", StringComparison.OrdinalIgnoreCase)))
                    _permCache.TryRemove(key, out _);
            }
        }

        /// <summary>防回写记录只在该用户再次读取时才清；大组失效后多数成员可能不再登录，按量顺带清掉过期项。</summary>
        private const int GuardPruneThreshold = 1024;

        private static void PruneExpiredGuards()
        {
            var now = DateTime.UtcNow;
            foreach (var pair in _noCacheUntil)
            {
                if (pair.Value <= now) _noCacheUntil.TryRemove(pair);
            }
        }

        private static bool CanCache(string userKey)
        {
            var now = DateTime.UtcNow;
            if (now.Ticks < Interlocked.Read(ref _noCacheAllUntilTicks)) return false;
            if (_noCacheUntil.TryGetValue(userKey, out var until))
            {
                if (now < until) return false;
                _noCacheUntil.TryRemove(new KeyValuePair<string, DateTime>(userKey, until));
            }
            return true;
        }

        private string CacheKey => UserId + "\u001f" + OrgId + "\u001f" + EnterpriseId;

        private HashSet<string> CacheAndReturn(HashSet<string> perms)
        {
            if (string.IsNullOrEmpty(OrgId) && CanCache(UserId))
            {
                _permCache[CacheKey] = (DateTime.UtcNow.Add(CacheDuration), perms);
            }
            return perms;
        }

        public void InvalidatePermissions(string? userId = null)
        {
            InvalidateCache(userId);
            ResetSnapshot();
        }

        // ---------------- 授权快照 ----------------
        // 快照以“一次操作”为单位：用户行、有效角色（含管理员/数据范围属性）、权限集在一次操作内只取一次，
        // 安全戳校验、是否不受限、数据范围、权限判断都基于同一份快照：后续判断 0 SQL，且同一操作内结论一致。
        // - HTTP 请求：没有显式操作，一个请求作用域一份快照。
        // - Blazor 页面会话：作用域跨很多次操作，宿主在每次入站活动外层 AuthorizationOperation.Begin()，
        //   每次操作开始时重取并校验安全戳，跨节点改密/强制下线在下一次操作立即生效，没有时间窗口。
        //   页面会话里出现过显式操作后，操作之外的判断（如后台回调）一律不复用快照，避免长作用域持有身份缓存。

        private sealed class Snapshot
        {
            public SysUser? User;
            public List<EffectiveRoleGrant> Roles = new();
            public bool Failed;
            public HashSet<string> DisabledModules = new(StringComparer.Ordinal);
        }

        private Task<Snapshot>? _snapshot;
        private string? _snapshotFor;
        private long _snapshotGeneration;
        private object? _snapshotOperation;
        private bool _hasSeenOperation;
        private HashSet<string>? _requestPerms;

        private void ResetSnapshot()
        {
            _snapshot = null;
            _snapshotFor = null;
            _snapshotOperation = null;
            _requestPerms = null;
        }

        private Task<Snapshot> GetSnapshotAsync()
        {
            var uid = CacheKey;
            var generation = AuthorizationChanges.Generation;
            var operation = AuthorizationOperation.Current;
            if (operation != null) _hasSeenOperation = true;
            var outsideOperationInLongScope = operation == null && _hasSeenOperation;
            if (_snapshot == null || outsideOperationInLongScope
                || !ReferenceEquals(_snapshotOperation, operation)
                || !string.Equals(_snapshotFor, uid, StringComparison.Ordinal)
                || _snapshotGeneration != generation)
            {
                _requestPerms = null;
                _snapshotFor = uid;
                _snapshotGeneration = generation;
                _snapshotOperation = operation;
                _snapshot = LoadSnapshotAsync();
            }
            return _snapshot;
        }

        private async Task<Snapshot> LoadSnapshotAsync()
        {
            var snap = new Snapshot();
            try
            {
                snap.User = await ResolveUserAsync();
                var disabledModules = await _db.Queryable<SysModule>().Where(x => !x.IsEnabled)
                    .Select(x => x.ModuleCode).ToListAsync();
                snap.DisabledModules.UnionWith(disabledModules.Select(PermissionCodes.NormalizeModule));
                if (snap.User != null && !snap.User.IsAdmin)
                    snap.Roles = await EffectiveRoleQuery.LoadRolesAsync(_db, snap.User.Id, OrgId);
            }
            catch
            {
                // 失败关闭：无用户、无角色
                snap.User = null;
                snap.Roles = new();
                snap.Failed = true;
            }
            return snap;
        }

        public async Task<bool> HasPermissionAsync(string permissionCode)
        {
            if (string.IsNullOrWhiteSpace(permissionCode)) return false;
            if (string.IsNullOrEmpty(UserId)) return false;
            if (!await ValidateSecurityStampAsync()) return false;
            var snapshot = await GetSnapshotAsync();
            if (snapshot.Failed || (PermissionCodes.TryParse(permissionCode, out var module, out _, out _) &&
                snapshot.DisabledModules.Contains(module))) return false;
            if (await IsUnrestrictedAsync()) return true;

            var grantedPerms = await GetGrantedPermissionsAsync();
            return PermissionCodes.GrantedContains(grantedPerms, permissionCode);
        }

        public async Task<HashSet<string>> GetGrantedPermissionsAsync()
        {
            if (string.IsNullOrEmpty(UserId)) return new HashSet<string>(StringComparer.Ordinal);
            if (!await ValidateSecurityStampAsync()) return new HashSet<string>(StringComparer.Ordinal);
            var snap = await GetSnapshotAsync();
            if (snap.Failed) return new HashSet<string>(StringComparer.Ordinal);
            if (_requestPerms != null) return _requestPerms;

            if (string.IsNullOrEmpty(OrgId) && _permCache.TryGetValue(CacheKey, out var cached) && cached.ExpireAt > DateTime.UtcNow)
                return _requestPerms = EnabledPermissions(cached.Perms, snap);

            var perms = new HashSet<string>(StringComparer.Ordinal);
            if (await IsUnrestrictedAsync())
            {
                perms.Add("*"); // 管理员向前端返回 *；HasPermissionAsync 仍走 IsUnrestrictedAsync
                return _requestPerms = CacheAndReturn(perms);
            }
            if (snap.User == null || snap.Roles.Count == 0)
                return _requestPerms = snap.Failed ? perms : CacheAndReturn(perms);

            try
            {
                var roleIds = snap.Roles.Select(r => r.RoleId).ToList();
                var rolePerms = await _db.Queryable<SysPermGrant>()
                    .Where(g => roleIds.Contains(g.RoleId))
                    .Select(g => g.PermissionCode)
                    .ToListAsync();
                foreach (var code in rolePerms)
                {
                    if (!string.IsNullOrEmpty(code)) perms.Add(code.Trim());
                }
            }
            catch
            {
                return _requestPerms = perms; // 失败关闭，不缓存
            }

            return _requestPerms = EnabledPermissions(CacheAndReturn(perms), snap);
        }

        private HashSet<string> EnabledPermissions(HashSet<string> permissions, Snapshot snapshot)
            => _implications.Expand(permissions, code => !PermissionCodes.TryParse(code, out var module, out _, out _) ||
                !snapshot.DisabledModules.Contains(module)).EffectiveCodes;

        public async Task<bool> ValidateSecurityStampAsync()
        {
            if (_explicitUserId != null && ClaimsUser?.Identity?.IsAuthenticated != true)
            {
                return true;
            }

            var tokenStamp = ClaimsUser?.FindFirst("SecurityStamp")?.Value;
            if (string.IsNullOrEmpty(tokenStamp) && ClaimsUser?.Identity?.IsAuthenticated != true)
                return true; // 匿名：没有会话可校验

            var user = (await GetSnapshotAsync()).User;
            if (user == null || !user.IsEnabled) return false;
            if (user.ExpireTime.HasValue && DateTime.UtcNow > user.ExpireTime.Value) return false;
            return SecurityStampRule.Matches(user.SecurityStamp, tokenStamp);
        }

        /// <summary>
        /// 用户本身是管理员，或任一有效角色（含经用户组获得的）是管理员角色。
        /// </summary>
        public async Task<bool> IsUnrestrictedAsync()
        {
            if (IsAdmin) return true;
            var snap = await GetSnapshotAsync();
            if (snap.User == null) return false;
            return snap.User.IsAdmin || snap.Roles.Any(r => r.IsAdmin);
        }

        private async Task<SysUser?> ResolveUserAsync()
        {
            var isNumericId = long.TryParse(UserId, out var parsedUid);
            return await _db.Queryable<SysUser>()
                .Where(u => u.UserCode == UserId || (isNumericId && u.Id == parsedUid))
                .FirstAsync();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using SqlSugar;

namespace ACLPlugins.Core.Rbac.Services
{
    public enum RoleSourceKind
    {
        Direct = 1,
        Group = 2
    }

    public sealed class RoleSourceInfo
    {
        public RoleSourceKind Kind { get; init; }
        public long? GroupId { get; init; }
        public string? GroupCode { get; init; }
        public string? GroupName { get; init; }

        public string Label => Kind == RoleSourceKind.Direct
            ? "直派"
            : GroupName ?? GroupCode ?? GroupId?.ToString() ?? string.Empty;
    }

    public sealed class EffectiveRoleInfo
    {
        public long RoleId { get; init; }
        public string RoleCode { get; init; } = string.Empty;
        public string RoleName { get; init; } = string.Empty;
        public bool IsAdmin { get; init; }
        public List<RoleSourceInfo> Sources { get; init; } = new();
    }

    public sealed class EffectivePermissionInfo
    {
        public string Code { get; init; } = string.Empty;
        public List<string> RoleCodes { get; init; } = new();
    }

    public sealed class UserGroupMembershipInfo
    {
        public long GroupId { get; init; }
        public string GroupCode { get; init; } = string.Empty;
        public string GroupName { get; init; } = string.Empty;
        public string? OrgId { get; init; }
        public bool IsEnabled { get; init; }
    }

    /// <summary>用户有效授权的只读快照，供排障：每个角色 / 权限码说明来源。</summary>
    public sealed class EffectiveAccessReport
    {
        public long UserId { get; init; }
        public string UserCode { get; init; } = string.Empty;
        public string UserName { get; init; } = string.Empty;
        public bool IsEnabled { get; init; }

        /// <summary>用户主档上的超级管理员标记。</summary>
        public bool IsAdminUser { get; init; }

        /// <summary>最终是否不受限：用户是管理员，或任一有效角色是管理员角色。</summary>
        public bool IsAdmin { get; init; }

        public List<EffectiveRoleInfo> Roles { get; init; } = new();
        public List<EffectivePermissionInfo> Permissions { get; init; } = new();

        /// <summary>用户所在的全部用户组（含已停用、不贡献角色的组）。</summary>
        public List<UserGroupMembershipInfo> Groups { get; init; } = new();
    }

    public interface IEffectiveAccessService
    {
        /// <summary>按用户 Id 或账号查询；用户不存在返回 null。</summary>
        Task<EffectiveAccessReport?> GetAsync(string userIdOrCode);

        Task<EffectiveAccessReport?> GetAsync(long userId);
    }

    public sealed class EffectiveAccessService : IEffectiveAccessService
    {
        private readonly ISqlSugarClient _db;
        private readonly ACLPlugins.Security.ICurrentUserService? _currentUser;

        public EffectiveAccessService(ISqlSugarClient db, ACLPlugins.Security.ICurrentUserService? currentUser = null)
        {
            _db = db;
            _currentUser = currentUser;
        }

        public async Task<EffectiveAccessReport?> GetAsync(string userIdOrCode)
        {
            if (string.IsNullOrWhiteSpace(userIdOrCode)) return null;
            var key = userIdOrCode.Trim();
            var isNumeric = long.TryParse(key, out var parsed);
            var user = await _db.Queryable<SysUser>()
                .Where(u => u.UserCode == key || (isNumeric && u.Id == parsed))
                .FirstAsync();
            return user == null ? null : await BuildAsync(user);
        }

        public async Task<EffectiveAccessReport?> GetAsync(long userId)
        {
            var user = await _db.Queryable<SysUser>().Where(u => u.Id == userId).FirstAsync();
            return user == null ? null : await BuildAsync(user);
        }

        private async Task<EffectiveAccessReport> BuildAsync(SysUser user)
        {
            var links = await EffectiveRoleQuery.LoadLinksAsync(_db, user.Id, _currentUser?.OrgId);
            var roleIds = links.Select(l => l.RoleId).Distinct().ToList();

            var groups = await _db.Queryable<SysUserGroupMember>()
                .InnerJoin<SysUserGroup>((m, g) => m.GroupId == g.Id)
                .Where((m, g) => m.UserId == user.Id && g.IsDeleted == false)
                .Select((m, g) => g)
                .ToListAsync();
            var groupById = groups.GroupBy(g => g.Id).ToDictionary(g => g.Key, g => g.First());

            var roles = roleIds.Count == 0
                ? new List<SysRole>()
                : await _db.Queryable<SysRole>().Where(r => roleIds.Contains(r.Id)).ToListAsync();

            var roleInfos = roles
                .OrderBy(r => r.RoleCode, StringComparer.OrdinalIgnoreCase)
                .Select(r => new EffectiveRoleInfo
                {
                    RoleId = r.Id,
                    RoleCode = r.RoleCode,
                    RoleName = r.RoleName,
                    IsAdmin = r.IsAdmin,
                    Sources = links
                        .Where(l => l.RoleId == r.Id)
                        .OrderBy(l => l.GroupId.HasValue)
                        .Select(l => ToSource(l, groupById))
                        .ToList()
                })
                .ToList();

            var grants = roleIds.Count == 0
                ? new List<SysPermGrant>()
                : await _db.Queryable<SysPermGrant>().Where(g => roleIds.Contains(g.RoleId)).ToListAsync();
            var roleCodeById = roles.ToDictionary(r => r.Id, r => r.RoleCode);

            var permissions = grants
                .Where(g => !string.IsNullOrWhiteSpace(g.PermissionCode))
                .GroupBy(g => g.PermissionCode.Trim(), StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new EffectivePermissionInfo
                {
                    Code = g.Key,
                    RoleCodes = g.Select(x => roleCodeById.TryGetValue(x.RoleId, out var code) ? code : x.RoleId.ToString())
                        .Distinct(StringComparer.Ordinal)
                        .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                        .ToList()
                })
                .ToList();

            return new EffectiveAccessReport
            {
                UserId = user.Id,
                UserCode = user.UserCode,
                UserName = user.UserName,
                IsEnabled = user.IsEnabled,
                IsAdminUser = user.IsAdmin,
                IsAdmin = user.IsAdmin || roles.Any(r => r.IsAdmin && r.IsEnabled),
                Roles = roleInfos,
                Permissions = permissions,
                Groups = groupById.Values
                    .OrderBy(g => g.GroupCode, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new UserGroupMembershipInfo
                    {
                        GroupId = g.Id,
                        GroupCode = g.GroupCode,
                        GroupName = g.GroupName,
                        OrgId = g.OrgId,
                        IsEnabled = g.IsEnabled
                    })
                    .ToList()
            };
        }

        private static RoleSourceInfo ToSource(EffectiveRoleLink link, IReadOnlyDictionary<long, SysUserGroup> groups)
        {
            if (link.GroupId is not long groupId)
            {
                return new RoleSourceInfo { Kind = RoleSourceKind.Direct };
            }

            groups.TryGetValue(groupId, out var group);
            return new RoleSourceInfo
            {
                Kind = RoleSourceKind.Group,
                GroupId = groupId,
                GroupCode = group?.GroupCode,
                GroupName = group?.GroupName
            };
        }
    }
}

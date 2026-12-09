using System.Text.Json.Serialization;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations.Pipeline;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 系统角色实体。
    /// </summary>
    [Table("SYS_ROLE")]
    [BusinessRules(typeof(SysRoleRules))]
    public partial class SysRole : BaseEntity
    {

        [Required]
        [MaxLength(100)]
        [Display(Name = "角色编码")]
        public partial string RoleCode { get; set; }

        [Required]
        [MaxLength(100)]
        [Display(Name = "角色名称")]
        public partial string RoleName { get; set; }

        [ManagedProperty(DefaultValue = false)]
        [Display(Name = "是否管理员角色")]
        public partial bool IsAdmin { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }

        [MaxLength(500)]
        [Display(Name = "角色说明")]
        public partial string? Description { get; set; }

        // 组织范围是角色聚合的一部分，通过 Organizations 子列表随角色原子保存。
        // 权限、用户和用户组是独立授权关系，只能走各自带校验和审计的接口；不随角色保存。

        [Display(Name = "所属组织")]
        public partial List<SysRoleOrg> Organizations { get; }

        [NotMapped]
        [Display(Name = "所属组织")]
        public partial string OrganizationNames { get; set; }
    }

    /// <summary>
    /// 维护角色防提权：全局管理员以外的人不能建、改、删管理员角色，
    /// 授权只能授出自己持有的权限码。仓储直接写入不经过保存规则，授权服务要自己调 <see cref="EnsureCanGrantAsync"/>。
    /// </summary>
    public static class SysRoleRules
    {
        public static async Task OnSavingAsync(SysRole entity, DataAction action, IServiceProvider sp)
        {
            var current = sp.GetService<ICurrentUserService>();
            var unrestricted = current != null && await current.IsUnrestrictedAsync();
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var inserting = action is DataAction.Insert or DataAction.Copy;
            var stored = !inserting && action is DataAction.Update or DataAction.Delete
                ? await db.Queryable<SysRole>().InSingleAsync(entity.Id)
                : null;
            var storedScopes = stored == null
                ? new List<string>()
                : await SysRoleOrganizations.GetOrgCodesAsync(db, stored.Id);

            if (stored != null && !unrestricted)
            {
                EnsureNotAdminRole(stored);
                if (current == null || storedScopes.Contains(IHasOrg.Global, StringComparer.Ordinal)
                    || !storedScopes.Contains(current.OrgId ?? string.Empty, StringComparer.Ordinal))
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只能维护当前登录组织范围内的角色。");
            }

            if (action == DataAction.Delete)
            {
                if (stored != null)
                    await db.Deleteable<SysRoleOrg>().Where(x => x.RoleId == stored.Id).ExecuteCommandAsync();
                return;
            }
            if (action is not (DataAction.Insert or DataAction.Copy or DataAction.Update)) return;

            var isAdmin = inserting ? entity.IsAdmin
                : DirtyValue.Pick(entity, nameof(SysRole.IsAdmin), entity.IsAdmin, stored!.IsAdmin);
            if (!unrestricted && isAdmin)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有平台管理员能创建或维护管理员角色。");

            if (!inserting && !unrestricted)
            {
                var requestedScopes = await RequestedScopesAsync(entity, stored, db);
                if (!SameScopes(storedScopes, requestedScopes))
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有平台管理员能修改角色所属组织。");
            }
        }

        public static async Task OnAggregateSavedAsync(SysRole entity, DataAction action, IServiceProvider sp)
        {
            if (action == DataAction.Delete) return;
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var role = action is DataAction.Insert or DataAction.Copy
                ? entity
                : await db.Queryable<SysRole>().Where(x => x.Id == entity.Id && !x.IsDeleted).FirstAsync();
            if (role == null) return;
            await ValidatePersistedScopesAsync(db, role, sp.GetService<ICurrentUserService>());
        }

        public static async Task ValidatePersistedScopesAsync(ISqlSugarClient db, SysRole role, ICurrentUserService? current = null)
        {
            var unrestricted = current == null || await current.IsUnrestrictedAsync();
            var scopes = await SysRoleOrganizations.GetOrgCodesAsync(db, role.Id);
            await ValidateScopesAsync(scopes, role.IsAdmin, unrestricted, current, db);
            await EnsureRoleCodeAvailableAsync(db, role.RoleCode, scopes, role.Id);
        }

        public static async Task EnsureCanGrantAsync(
            ICurrentUserService? current, ISqlSugarClient db, long roleId, IEnumerable<string> permissionCodes)
        {
            var role = await db.Queryable<SysRole>().Where(x => x.Id == roleId && !x.IsDeleted).FirstAsync()
                ?? throw new ACLPlugins.Abstractions.Routing.NotFoundException("角色不存在。");
            var unrestricted = current != null && await current.IsUnrestrictedAsync();
            if (!unrestricted)
            {
                EnsureNotAdminRole(role);
                if (current == null)
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("无法确认当前用户的授权范围。");
                var scopes = await SysRoleOrganizations.GetOrgCodesAsync(db, role.Id);
                var activeOrg = current.OrgId ?? string.Empty;
                if (scopes.Contains(IHasOrg.Global, StringComparer.Ordinal)
                    || !scopes.Contains(activeOrg, StringComparer.Ordinal))
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只能维护当前登录组织范围内的角色权限。");
                if (scopes.Count != 1)
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("跨组织角色权限只能由平台管理员维护。");

                var granted = await current.GetGrantedPermissionsAsync();
                var beyond = permissionCodes.Where(code => !string.IsNullOrWhiteSpace(code))
                    .Select(code => code.Trim()).Distinct(StringComparer.Ordinal)
                    .Where(code => !PermissionCodes.GrantedContains(granted, code)).ToList();
                if (beyond.Count > 0)
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("不能授予自己没有的权限。");
            }
        }

        private static async Task<List<string>> RequestedScopesAsync(SysRole entity, SysRole? stored, ISqlSugarClient db)
        {
            if (DirtyValue.IsDirty(entity, nameof(SysRole.Organizations))
                || (stored == null && entity.HasLoadedProperty(SysRole.OrganizationsProperty)))
                return SysRoleOrganizations.Normalize(entity.Organizations.Select(x => x.OrgId));
            return stored == null ? new List<string>() : await SysRoleOrganizations.GetOrgCodesAsync(db, stored.Id);
        }

        private static bool SameScopes(IReadOnlyCollection<string> left, IReadOnlyCollection<string> right)
            => left.OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(right.OrderBy(x => x, StringComparer.Ordinal), StringComparer.Ordinal);

        private static async Task ValidateScopesAsync(
            IReadOnlyCollection<string> scopes, bool isAdmin, bool unrestricted, ICurrentUserService? current, ISqlSugarClient db)
        {
            if (scopes.Count == 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请至少选择一个所属组织。");
            var global = scopes.Contains(IHasOrg.Global, StringComparer.Ordinal);
            if (global && scopes.Count != 1)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("全局角色不能同时选择具体组织。");
            if (global && current != null && !unrestricted)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有平台管理员能创建或维护全局角色。");
            if (isAdmin && !global)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("管理员角色必须是全局角色。");

            var concrete = scopes.Where(x => x != IHasOrg.Global).ToList();
            if (concrete.Count == 0) return;
            var nodes = await db.Queryable<SysOrg>().Where(x => !x.IsDeleted).ToListAsync();
            var invalid = concrete.Where(code => OrganizationScopeNodes.Eligible(nodes, code).Count == 0).ToList();
            if (invalid.Count > 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException(
                    $"组织「{string.Join("、", invalid)}」不是有效的登录组织。");
            if (!unrestricted && current != null
                && (concrete.Count != 1 || !string.Equals(concrete[0], current.OrgId, StringComparison.Ordinal)))
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException("组织管理员只能维护当前登录组织的角色。");
        }

        public static async Task EnsureRoleCodeAvailableAsync(ISqlSugarClient db, string? roleCode, IReadOnlyCollection<string> scopes, long ignoreId)
        {
            if (string.IsNullOrWhiteSpace(roleCode)) return;
            var normalizedCode = roleCode.Trim().ToUpper();
            var candidateIds = await db.Queryable<SysRole>()
                .Where(x => x.Id != ignoreId && !x.IsDeleted && x.RoleCode.ToUpper() == normalizedCode)
                .Select(x => x.Id)
                .ToListAsync();
            if (candidateIds.Count == 0) return;

            var candidateLinks = await db.Queryable<SysRoleOrg>()
                .Where(x => candidateIds.Contains(x.RoleId) && !x.IsDeleted)
                .Select(x => new { x.RoleId, x.OrgId })
                .ToListAsync();
            var scopesByRole = candidateLinks
                .GroupBy(x => x.RoleId)
                .ToDictionary(g => g.Key, g => SysRoleOrganizations.Normalize(g.Select(x => x.OrgId)));
            foreach (var candidateId in candidateIds)
            {
                var otherScopes = scopesByRole.TryGetValue(candidateId, out var list)
                    ? list
                    : new List<string>();
                if (scopes.Contains(IHasOrg.Global, StringComparer.Ordinal)
                    || otherScopes.Contains(IHasOrg.Global, StringComparer.Ordinal)
                    || scopes.Intersect(otherScopes, StringComparer.Ordinal).Any())
                    throw new ACLPlugins.Abstractions.Routing.ConflictException("角色编码在所属组织范围内已存在。");
            }
        }

        private static void EnsureNotAdminRole(SysRole role)
        {
            if (role.IsAdmin)
                throw new ACLPlugins.Abstractions.Routing.ForbiddenException($"只有平台管理员能修改管理员角色「{role.RoleCode}」。");
        }

    }

    /// <summary>角色与登录组织的多对多范围。全局角色使用唯一的 * 关系行。</summary>
    [Table("SYS_ROLE_ORG"), HardDelete, BusinessRules(typeof(SysRoleOrgRules))]
    public partial class SysRoleOrg : BaseEntity
    {
        [ParentId]
        [Required, NotDuplicate(Group = "RoleOrganization")]
        [Display(Name = "角色")]
        public partial long RoleId { get; set; }

        [JsonIgnore]
        public partial SysRole? Role { get; set; }

        [Required, MaxLength(IHasOrg.MaxLength), NotDuplicate(Group = "RoleOrganization")]
        [Display(Name = "组织")]
        public partial string OrgId { get; set; }
    }

    public static class SysRoleOrganizations
    {
        public static List<string> Normalize(IEnumerable<string?> scopes)
            => scopes.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!.Trim())
                .Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();

        public static async Task<List<string>> GetOrgCodesAsync(ISqlSugarClient db, long roleId)
        {
            var codes = await db.Queryable<SysRoleOrg>()
                .Where(x => x.RoleId == roleId && !x.IsDeleted)
                .Select(x => x.OrgId).ToListAsync();
            return Normalize(codes);
        }

        public static async Task<bool> AppliesToOrgAsync(
            ISqlSugarClient db, SysRole role, string? orgCode, bool includeGlobal = true)
        {
            if (string.IsNullOrWhiteSpace(orgCode)) return false;
            var scopes = await GetOrgCodesAsync(db, role.Id);
            return scopes.Contains(orgCode, StringComparer.Ordinal)
                || (includeGlobal && scopes.Contains(IHasOrg.Global, StringComparer.Ordinal));
        }
    }

    public static class SysRoleOrgRules
    {
        public static async Task OnSavingAsync(SysRoleOrg entity, DataAction action, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var stored = action is DataAction.Update or DataAction.Delete
                ? await db.Queryable<SysRoleOrg>().InSingleAsync(entity.Id) : null;
            var roleId = stored == null ? entity.RoleId : DirtyValue.Pick(entity, nameof(SysRoleOrg.RoleId), entity.RoleId, stored.RoleId);
            var orgId = (stored == null ? entity.OrgId : DirtyValue.Pick(entity, nameof(SysRoleOrg.OrgId), entity.OrgId, stored.OrgId))?.Trim();

            if (stored != null && roleId != stored.RoleId)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("角色组织关系不能更换所属角色。");
            if (stored != null && action == DataAction.Update && !string.Equals(orgId, stored.OrgId, StringComparison.Ordinal))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请通过多选组织更新角色范围。");
            if (roleId <= 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("角色不存在。");

            var current = sp.GetService<ICurrentUserService>();
            var unrestricted = current != null && await current.IsUnrestrictedAsync();
            if (action == DataAction.Delete)
            {
                if (!unrestricted && orgId == IHasOrg.Global)
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有平台管理员能修改全局角色范围。");
                var guard = SysUserRules.Guard(sp);
                if (guard != null && orgId != IHasOrg.Global)
                    await guard.EnsureCanManageMembershipAsync(orgId ?? "", false);
                return;
            }
            if (string.IsNullOrWhiteSpace(orgId))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择角色所属组织。");
            if (orgId == IHasOrg.Global)
            {
                if (!unrestricted) throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有平台管理员能设置全局角色。");
            }
            else
            {
                var guard = SysUserRules.Guard(sp);
                if (guard != null) await guard.EnsureCanManageMembershipAsync(orgId, false);
            }

            entity.RoleId = roleId;
            entity.OrgId = orgId;
        }

        public static async Task OnAggregateSavedAsync(SysRoleOrg entity, DataAction action, IServiceProvider sp)
        {
            if (action == DataAction.Delete && SaveScope.IsNew(sp, entity.RoleId)) return;
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var role = await db.Queryable<SysRole>().Where(x => x.Id == entity.RoleId && !x.IsDeleted).FirstAsync()
                ?? throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("角色不存在。");
            await SysRoleRules.ValidatePersistedScopesAsync(db, role, sp.GetService<ICurrentUserService>());
        }
    }
}

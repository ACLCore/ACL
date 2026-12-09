using System;
using System.Collections.Generic;
using System.Linq;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using ACLPlugins.Data.Operations.Pipeline;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 用户的登录组织授权。组织节点通过 Scopes 配置，不会因此成为可切换组织。
    /// </summary>
    // 成员移除保留独立审计日志，关系本身硬删除，允许重新加入并保持联合唯一键。
    [Table("SYS_USER_ORG"), HardDelete]
    [BusinessRules(typeof(SysUserOrgRules))]
    public partial class SysUserOrg : BaseEntity
    {
        [ParentId]
        [Required]
        [NotDuplicate(Group = "UserOrganization")]
        [Display(Name = "所属用户")]
        public partial long UserId { get; set; }

        public partial SysUser? User { get; set; }

        [Ref(nameof(User), nameof(User.UserCode))]
        [Display(Name = "用户账号")]
        public partial string UserCode { get; }

        [Ref(nameof(User), nameof(User.UserName))]
        [Display(Name = "用户姓名")]
        public partial string UserName { get; }

        [Required]
        [MaxLength(IHasOrg.MaxLength)]
        [NotDuplicate(Group = "UserOrganization")]
        [Display(Name = "组织")]
        public partial string OrgId { get; set; }


        [Display(Name = "数据范围")]
        public partial string ScopeNames { get; }

        public partial string ScopeCodes { get; }

        public partial List<SysUserOrgScope> Scopes { get; }

        [ManagedProperty(DefaultValue = false)]
        [Display(Name = "默认组织")]
        public partial bool IsDefault { get; set; }

        /// <summary>该用户是这个节点及全部下级的组织管理员。只限定能管哪些行，不带权限码。</summary>
        [ManagedProperty(DefaultValue = false)]
        [Display(Name = "组织管理员")]
        public partial bool IsOrgAdmin { get; set; }
    }

    public static class SysUserOrgRules
    {
        public static async Task OnSavingAsync(SysUserOrg entity, DataAction action, IServiceProvider sp)
        {
            var guard = SysUserRules.Guard(sp);
            var db = sp.GetRequiredService<ISqlSugarClient>();

            if (action is DataAction.Insert or DataAction.Copy)
            {
                entity.OrgId = (entity.OrgId ?? "").Trim();
                if (guard != null)
                {
                    // 同一次保存里刚新建的用户还没有所属组织，由主表整单检查把关
                    if (entity.UserId > 0 && !SaveScope.IsNew(sp, entity.UserId))
                        await guard.EnsureCanEditMembershipsOfAsync(entity.UserId);
                    await guard.EnsureCanManageMembershipAsync(entity.OrgId, entity.IsOrgAdmin);
                }
                await EnsureDefaultAsync(db, entity.UserId, entity.Id, entity.IsDefault);
                await EnsureTargetAsync(db, entity.UserId, entity.OrgId, entity.Id);
                if (guard != null)
                    await guard.RecordMembershipChangeAsync(entity.UserId, null, false, entity.OrgId, entity.IsOrgAdmin, kick: false);
                return;
            }

            var stored = await db.Queryable<SysUserOrg>().InSingleAsync(entity.Id);
            if (stored == null) return;
            // 行不能换主人：否则可以把别人的组织管理员行转到自己名下（子表整单保存会把外键改成当前用户，也在这里拦住）
            if (action == DataAction.Update && entity.UserId != stored.UserId)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("所属组织的行不能改到别的用户名下，请删除后重新添加。");
            if (guard != null) await guard.EnsureCanEditMembershipsOfAsync(stored.UserId);

            if (action == DataAction.Delete)
            {
                if (guard != null)
                {
                    await guard.EnsureCanManageMembershipAsync(stored.OrgId, stored.IsOrgAdmin);
                    await guard.RecordMembershipChangeAsync(stored.UserId, stored.OrgId, stored.IsOrgAdmin, null, false, kick: true);
                }
                else await KickAsync(sp, db, stored.UserId);
                await RoleOrgGrant.OnMembershipRemovedAsync(stored, sp);
                return;
            }

            if (action != DataAction.Update) return;

            var orgId = (DirtyValue.Pick(entity, nameof(SysUserOrg.OrgId), entity.OrgId, stored.OrgId) ?? "").Trim();
            var isOrgAdmin = DirtyValue.Pick(entity, nameof(SysUserOrg.IsOrgAdmin), entity.IsOrgAdmin, stored.IsOrgAdmin);
            var isDefault = DirtyValue.Pick(entity, nameof(SysUserOrg.IsDefault), entity.IsDefault, stored.IsDefault);
            var orgChanged = !string.Equals(orgId, stored.OrgId, StringComparison.Ordinal);
            await EnsureDefaultAsync(db, stored.UserId, entity.Id, isDefault);
            var grantedRoleIds = await db.Queryable<SysUserOrgRole>()
                .Where(link => link.UserId == stored.UserId && !link.IsDeleted).Select(link => link.RoleId).ToListAsync();
            var hasOrgRole = false;
            if (grantedRoleIds.Count > 0)
            {
                var roles = await db.Queryable<SysRole>().Where(role => grantedRoleIds.Contains(role.Id) && !role.IsDeleted).ToListAsync();
                foreach (var role in roles)
                {
                    if (!await SysRoleOrganizations.AppliesToOrgAsync(db, role, stored.OrgId)) continue;
                    hasOrgRole = true;
                    break;
                }
            }
            if (orgChanged && (hasOrgRole || await db.Queryable<SysUserOrgScope>().AnyAsync(x => x.UserOrgId == entity.Id && !x.IsDeleted)))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("已配置角色或范围的组织不能更换，请移除后重新添加组织授权。");
            if (!orgChanged && isOrgAdmin == stored.IsOrgAdmin && isDefault == stored.IsDefault) return;

            if (guard != null)
            {
                var adminFlagTouched = stored.IsOrgAdmin != isOrgAdmin || (orgChanged && stored.IsOrgAdmin);
                await guard.EnsureCanManageMembershipAsync(stored.OrgId, adminFlagTouched);
                if (orgChanged) await guard.EnsureCanManageMembershipAsync(orgId, adminFlagTouched);
            }
            if (orgChanged) await EnsureTargetAsync(db, stored.UserId, orgId, entity.Id);

            if (guard != null)
                await guard.RecordMembershipChangeAsync(stored.UserId, stored.OrgId, stored.IsOrgAdmin, orgId, isOrgAdmin, kick: true);
            else await KickAsync(sp, db, stored.UserId);
        }

        private static async Task EnsureDefaultAsync(ISqlSugarClient db, long userId, long rowId, bool isDefault)
        {
            if (isDefault && await db.Queryable<SysUserOrg>().AnyAsync(x => x.UserId == userId && x.Id != rowId && x.IsDefault && !x.IsDeleted))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("只能设置一个默认组织，请先取消原默认组织。");
        }

        private static async Task EnsureTargetAsync(ISqlSugarClient db, long userId, string orgId, long rowId)
        {
            if (string.IsNullOrWhiteSpace(orgId))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择组织。");
            var org = await db.Queryable<SysOrg>().Where(o => o.OrgCode == orgId).FirstAsync();
            if (org == null)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"组织「{orgId}」不存在。");
            if (OrganizationScopeNodes.Eligible(await db.Queryable<SysOrg>().ToListAsync(), orgId).Count == 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"组织「{orgId}」不是有效的登录组织，不能添加成员。");
            if (userId > 0 && await db.Queryable<SysUserOrg>()
                    .AnyAsync(l => l.UserId == userId && l.OrgId == orgId && l.Id != rowId && l.IsDeleted == false))
                throw new ACLPlugins.Abstractions.Routing.DuplicateException($"用户已经在组织「{orgId}」里了。");
        }

        // 没有组织守卫时（只有全局管理员能走到这里）也复用现成的踢下线
        private static async Task KickAsync(IServiceProvider sp, ISqlSugarClient db, long userId)
        {
            if (sp.GetService<IUserService>() is not IUserService users) return;
            var code = await db.Queryable<SysUser>().Where(u => u.Id == userId).Select(u => u.UserCode).FirstAsync();
            if (!string.IsNullOrEmpty(code)) await users.RefreshSecurityStampAsync(code);
        }
    }


    /// <summary>
    /// 用户与角色的关系。组织记在角色上，这张表只写用户和角色，两边都能按自己的外键查询。
    /// UserId 为聚合父键（用户新增/修改弹窗内可一并维护所属角色）；角色页的「用户」是附加子表，不随角色保存。
    /// </summary>
    [Table("SYS_USER_ORG_ROLE"), HardDelete, BusinessRules(typeof(SysUserOrgRoleRules))]
    public partial class SysUserOrgRole : BaseEntity
    {
        [ParentId]
        [Required, NotDuplicate(Group = "UserRole"), Display(Name = "用户")]
        public partial long UserId { get; set; }
        [JsonIgnore]
        public partial SysUser? User { get; set; }

        [RefId]
        [Required, NotDuplicate(Group = "UserRole"), Display(Name = "角色")]
        public partial long RoleId { get; set; }
        [JsonIgnore]
        public partial SysRole? Role { get; set; }

        [Ref(nameof(Role), nameof(Role.RoleCode))]
        [Display(Name = "角色编码")]
        public partial string RoleCode { get; }

        [Ref(nameof(Role), nameof(Role.RoleName))]
        [Display(Name = "角色名称")]
        public partial string RoleName { get; }

        [Ref(nameof(User), nameof(User.UserCode))]
        [Display(Name = "用户账号")]
        public partial string UserCode { get; }

        [Ref(nameof(User), nameof(User.UserName))]
        [Display(Name = "用户姓名")]
        public partial string UserName { get; }

        /// <summary>角色适用组织摘要，由页面按角色组织关系批量装配。</summary>
        [NotMapped]
        [Display(Name = "组织名称")]
        public partial string OrganizationName { get; set; }

        [Ref(nameof(Role), nameof(Role.IsEnabled))]
        [Display(Name = "角色状态")]
        public partial bool RoleEnabled { get; }
    }

    [Table("SYS_USER_ORG_SCOPE"), HardDelete, BusinessRules(typeof(SysUserOrgScopeRules))]
    public partial class SysUserOrgScope : BaseEntity
    {
        [ParentId]
        [Required, NotDuplicate(Group = "MembershipNode")]
        public partial long UserOrgId { get; set; }
        public partial SysUserOrg? UserOrg { get; set; }
        [Required, MaxLength(IHasOrg.MaxLength), NotDuplicate(Group = "MembershipNode"), Display(Name = "组织节点")]
        public partial string NodeCode { get; set; }
    }

    public static class UserOrgAuthorizationRules
    {
        public static async Task<SysUserOrg> RequireAsync(long id, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var link = await db.Queryable<SysUserOrg>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
                ?? throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请先保存组织授权。");
            var guard = SysUserRules.Guard(sp);
            if (guard != null)
            {
                await guard.EnsureCanEditMembershipsOfAsync(link.UserId);
                await guard.EnsureCanManageMembershipAsync(link.OrgId, false);
            }
            return link;
        }

        public static async Task AuditAsync(SysUserOrg link, string description, IServiceProvider sp)
        {
            var current = sp.GetService<ACLPlugins.Security.ICurrentUserService>();
            var db = sp.GetRequiredService<ISqlSugarClient>();
            await db.Insertable(new SysRbacAuditLog {
                Id = EntityRuntime.NextLongId(),
                BatchId = EntityRuntime.NextLongId(), ChangeType = RbacAuditChangeType.UserOrgAuthorization,
                Operation = RbacAuditOperation.Changed, TargetId = link.Id, TargetCode = link.OrgId,
                TargetName = "用户组织授权", SubjectId = link.UserId, SubjectCode = description,
                OperatorId = current?.UserId ?? "system", OperatorName = current?.UserName,
                OccurredAt = DateTime.UtcNow
            }).ExecuteCommandAsync();
        }

        public static async Task ChangedAsync(SysUserOrg link, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var guard = SysUserRules.Guard(sp);
            if (guard != null)
                await guard.RecordMembershipChangeAsync(link.UserId, link.OrgId, link.IsOrgAdmin, link.OrgId, link.IsOrgAdmin, kick: true);
            else if (sp.GetService<IUserService>() is IUserService users)
            {
                var code = await db.Queryable<SysUser>().Where(x => x.Id == link.UserId).Select(x => x.UserCode).FirstAsync();
                if (!string.IsNullOrEmpty(code)) await users.RefreshSecurityStampAsync(code);
            }
            sp.GetService<ACLPlugins.Security.ICurrentUserService>()?.InvalidatePermissions();
        }

        /// <summary>全局角色没有具体登录组织可挂时，仍记下这次分配。</summary>
        public static async Task NoteRoleWithoutOrganizationAsync(long userId, string description, IServiceProvider sp)
        {
            var current = sp.GetService<ACLPlugins.Security.ICurrentUserService>();
            var db = sp.GetRequiredService<ISqlSugarClient>();
            await db.Insertable(new SysRbacAuditLog {
                Id = EntityRuntime.NextLongId(),
                BatchId = EntityRuntime.NextLongId(), ChangeType = RbacAuditChangeType.UserOrgAuthorization,
                Operation = RbacAuditOperation.Changed, TargetId = userId, TargetCode = IHasOrg.Global,
                TargetName = "用户组织授权", SubjectId = userId, SubjectCode = description,
                OperatorId = current?.UserId ?? "system", OperatorName = current?.UserName,
                OccurredAt = DateTime.UtcNow
            }).ExecuteCommandAsync();
            current?.InvalidatePermissions();
            if (sp.GetService<IUserService>() is not IUserService users) return;
            var code = await db.Queryable<SysUser>().Where(x => x.Id == userId).Select(x => x.UserCode).FirstAsync();
            if (!string.IsNullOrEmpty(code)) await users.RefreshSecurityStampAsync(code);
        }
    }

    public static class SysUserOrgRoleRules
    {
        public static async Task OnSavingAsync(SysUserOrgRole entity, DataAction action, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var stored = action is DataAction.Update or DataAction.Delete
                ? await db.Queryable<SysUserOrgRole>().InSingleAsync(entity.Id) : null;
            var userId = stored == null ? entity.UserId : DirtyValue.Pick(entity, nameof(entity.UserId), entity.UserId, stored.UserId);
            var roleId = stored == null ? entity.RoleId : DirtyValue.Pick(entity, nameof(entity.RoleId), entity.RoleId, stored.RoleId);
            if (stored != null && (userId != stored.UserId || roleId != stored.RoleId))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("不能更换已分配的用户或角色。");
            if (userId <= 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择用户。");

            var role = roleId <= 0 ? null : await db.Queryable<SysRole>().Where(x => x.Id == roleId).FirstAsync();
            if (role == null)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("角色不存在。");
            var current = sp.GetService<ACLPlugins.Security.ICurrentUserService>();
            var unrestricted = current != null && await current.IsUnrestrictedAsync();
            var roleScopes = await SysRoleOrganizations.GetOrgCodesAsync(db, role.Id);
            if (roleScopes.Count == 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("该角色没有所属组织范围。");
            var global = roleScopes.Contains(IHasOrg.Global, StringComparer.Ordinal);
            var guard = SysUserRules.Guard(sp);

            if (action == DataAction.Delete)
            {
                if (global && !unrestricted)
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有平台管理员能收回全局角色。");
                if (!unrestricted && guard != null)
                {
                    await guard.EnsureCanEditMembershipsOfAsync(userId);
                    await guard.EnsureCanAssignRoleAsync(roleId);
                }
            }
            else
            {
                if (!role.IsEnabled || role.IsAdmin)
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择启用的普通角色；不能分配管理员角色。");
                if (global && !unrestricted)
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("只有平台管理员能分配全局角色。");
                if (!unrestricted && guard != null)
                {
                    await guard.EnsureCanEditMembershipsOfAsync(userId);
                    await guard.EnsureCanAssignRoleAsync(roleId);
                }
                if (await db.Queryable<SysUserOrgRole>().AnyAsync(x => x.UserId == userId && x.RoleId == roleId && x.Id != entity.Id && !x.IsDeleted))
                    throw new ACLPlugins.Abstractions.Routing.DuplicateException("该用户已分配此角色。");
            }

            var memberships = await db.Queryable<SysUserOrg>()
                .Where(x => x.UserId == userId && !x.IsDeleted).ToListAsync();
            if (action != DataAction.Delete && memberships.Count == 0 && !global)
            {
                var concrete = roleScopes.Where(x => !string.Equals(x, IHasOrg.Global, StringComparison.Ordinal)).ToList();
                if (concrete.Count > 0 && await UserOrgAffiliation.GrantWhenUnaffiliatedAsync(sp, userId, concrete))
                    memberships = await db.Queryable<SysUserOrg>()
                        .Where(x => x.UserId == userId && !x.IsDeleted).ToListAsync();
            }
            if (!unrestricted && guard != null)
            {
                var managed = await guard.GetManagedOrgCodesAsync();
                if (managed != null && !memberships.Any(member => managed.Contains(member.OrgId, StringComparer.Ordinal)))
                    throw new ACLPlugins.Abstractions.Routing.ForbiddenException("这个用户不在你的组织管理范围内。");
            }
            var eligibleMemberships = global
                ? memberships
                : memberships.Where(x => roleScopes.Contains(x.OrgId, StringComparer.Ordinal)).ToList();
            if (eligibleMemberships.Count == 0)
            {
                if (action == DataAction.Delete) return;
                if (global && memberships.Count == 0)
                {
                    entity.UserId = userId;
                    entity.RoleId = roleId;
                    await UserOrgAuthorizationRules.NoteRoleWithoutOrganizationAsync(
                        userId, $"角色 {action}: {stored?.RoleId} -> {roleId}", sp);
                    return;
                }
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("用户必须先加入角色适用的组织，才能分配该角色。");
            }

            var link = current?.OrgId is { Length: > 0 } currentOrg
                ? eligibleMemberships.FirstOrDefault(x => x.OrgId == currentOrg)
                : null;
            link ??= eligibleMemberships.FirstOrDefault(x => x.IsDefault) ?? eligibleMemberships[0];
            link = await UserOrgAuthorizationRules.RequireAsync(link.Id, sp);
            entity.UserId = userId;
            entity.RoleId = roleId;
            await UserOrgAuthorizationRules.AuditAsync(link, $"角色 {action}: {stored?.RoleId} -> {entity.RoleId}", sp);
            await UserOrgAuthorizationRules.ChangedAsync(link, sp);
        }
    }

    public static class SysUserOrgScopeRules
    {
        public static async Task OnSavingAsync(SysUserOrgScope entity, DataAction action, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var stored = action is DataAction.Update or DataAction.Delete ? await db.Queryable<SysUserOrgScope>().InSingleAsync(entity.Id) : null;
            var parent = stored == null ? entity.UserOrgId : DirtyValue.Pick(entity, nameof(entity.UserOrgId), entity.UserOrgId, stored.UserOrgId);
            if (stored != null && parent != stored.UserOrgId) throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("不能更换授权所属组织。");
            var link = await UserOrgAuthorizationRules.RequireAsync(parent, sp);
            if (action != DataAction.Delete)
            {
                var code = (stored == null ? entity.NodeCode : DirtyValue.Pick(entity, nameof(entity.NodeCode), entity.NodeCode, stored.NodeCode))?.Trim();
                var nodes = await db.Queryable<SysOrg>().Where(x => !x.IsDeleted).ToListAsync();
                var allowed = OrganizationScopeNodes.Selectable(nodes, link.OrgId);
                if (string.IsNullOrEmpty(code) || !allowed.Contains(code))
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择本组织下启用的组织节点。");
                var guard = SysUserRules.Guard(sp);
                if (guard != null) await guard.EnsureCanManageMembershipAsync(code, false);
                if (await db.Queryable<SysUserOrgScope>().AnyAsync(x => x.UserOrgId == parent && x.NodeCode == code && x.Id != entity.Id && !x.IsDeleted))
                    throw new ACLPlugins.Abstractions.Routing.DuplicateException("该节点已在指定范围中。");
                entity.NodeCode = code;
            }
            await UserOrgAuthorizationRules.AuditAsync(link, $"节点 {action}: {stored?.NodeCode} -> {entity.NodeCode}", sp);
            await UserOrgAuthorizationRules.ChangedAsync(link, sp);
        }
    }

    public readonly record struct UserOrganizationRoleLink(long RoleId, long? GroupId);
    public static class UserOrganizationRoles
    {
        public static async Task<List<UserOrganizationRoleLink>> LoadLinksAsync(ISqlSugarClient db, long userId, string? orgId = null)
        {
            if (string.IsNullOrWhiteSpace(orgId)) return new();
            var memberships = await db.Queryable<SysUserOrg>()
                .Where(x => x.UserId == userId && x.OrgId == orgId && !x.IsDeleted).ToListAsync();
            if (memberships.Count != 1) return new();
            if (OrganizationScopeNodes.Eligible(await db.Queryable<SysOrg>().Where(x => !x.IsDeleted).ToListAsync(), orgId).Count == 0)
                return new();

            var direct = await db.Queryable<SysUserOrgRole>()
                .InnerJoin<SysRole>((link, role) => link.RoleId == role.Id)
                .Where((link, role) => link.UserId == userId && !link.IsDeleted && role.IsEnabled && !role.IsDeleted && !role.IsAdmin
                    && SqlFunc.Subqueryable<SysRoleOrg>().Where(scope => scope.RoleId == role.Id && !scope.IsDeleted
                        && (scope.OrgId == orgId || scope.OrgId == IHasOrg.Global)).Any())
                .Select((link, role) => new { RoleId = role.Id }).ToListAsync();
            var groupRoles = await db.Queryable<SysUserGroupMember>()
                .InnerJoin<SysUserGroup>((member, group) => member.GroupId == group.Id)
                .InnerJoin<SysUserGroupRole>((member, group, groupRole) => groupRole.GroupId == group.Id)
                .InnerJoin<SysRole>((member, group, groupRole, role) => groupRole.RoleId == role.Id)
                .Where((member, group, groupRole, role) => member.UserId == userId && !member.IsDeleted
                    && group.OrgId == orgId && group.IsEnabled && !group.IsDeleted && !groupRole.IsDeleted
                    && role.IsEnabled && !role.IsDeleted && !role.IsAdmin
                    && SqlFunc.Subqueryable<SysRoleOrg>().Where(scope => scope.RoleId == role.Id
                        && scope.OrgId == orgId && !scope.IsDeleted).Any())
                .Select((member, group, groupRole, role) => new { RoleId = role.Id, GroupId = group.Id }).ToListAsync();
            return direct.Select(x => new UserOrganizationRoleLink(x.RoleId, null))
                .Concat(groupRoles.Select(x => new UserOrganizationRoleLink(x.RoleId, x.GroupId)))
                .Distinct().ToList();
        }

        public static async Task<List<string>> CodesAsync(ISqlSugarClient db, long userId, string? orgId)
        {
            var ids = (await LoadLinksAsync(db, userId, orgId)).Select(x => x.RoleId).Distinct().ToList();
            return ids.Count == 0 ? new() : await db.Queryable<SysRole>()
                .Where(x => ids.Contains(x.Id) && x.IsEnabled && !x.IsDeleted)
                .Select(x => x.RoleCode).ToListAsync();
        }
    }

    /// <summary>
    /// 用户还没有任何登录组织时，补上给定的组织。已有组织则不动，避免把人从别的组织拉进来。
    /// 按传入顺序，第一个作为默认组织。全局标记 <c>*</c> 不是登录组织，会跳过。
    /// </summary>
    public static class UserOrgAffiliation
    {
        public static async Task<bool> GrantWhenUnaffiliatedAsync(IServiceProvider sp, long userId, IReadOnlyList<string> orgIds)
        {
            if (userId <= 0 || orgIds == null || orgIds.Count == 0) return false;
            var db = sp.GetRequiredService<ISqlSugarClient>();
            if (await db.Queryable<SysUserOrg>().AnyAsync(x => x.UserId == userId && !x.IsDeleted))
                return false;

            var codes = new List<string>();
            foreach (var raw in orgIds)
            {
                var code = raw?.Trim();
                if (string.IsNullOrEmpty(code) || string.Equals(code, IHasOrg.Global, StringComparison.Ordinal)) continue;
                if (codes.Contains(code, StringComparer.Ordinal)) continue;
                codes.Add(code);
            }
            if (codes.Count == 0) return false;

            var repo = sp.GetRequiredService<IRepository<SysUserOrg>>();
            for (var i = 0; i < codes.Count; i++)
            {
                var row = new SysUserOrg
                {
                    UserId = userId,
                    OrgId = codes[i],
                    IsDefault = i == 0,
                    IsOrgAdmin = false
                };
                await SysUserOrgRules.OnSavingAsync(row, DataAction.Insert, sp);
                await repo.InsertAsync(row);
            }
            return true;
        }
    }

    /// <summary>
    /// 把角色分给用户。关系行只写用户和角色。
    /// 用户还没有任何登录组织时，分配具体组织的角色会补上该角色的适用组织。
    /// 删除组织成员关系时，只有当用户不再属于角色的任何适用组织，才清理该角色。
    /// </summary>
    public static class RoleOrgGrant
    {
        public static async Task GrantAsync(IServiceProvider sp, long userId, long roleId)
        {
            var link = new SysUserOrgRole { UserId = userId, RoleId = roleId };
            await SysUserOrgRoleRules.OnSavingAsync(link, DataAction.Insert, sp);
            await sp.GetRequiredService<IRepository<SysUserOrgRole>>().InsertAsync(link);
        }

        public static async Task OnMembershipRemovedAsync(SysUserOrg removed, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<ISqlSugarClient>();
            var links = await db.Queryable<SysUserOrgRole>().Where(x => x.UserId == removed.UserId && !x.IsDeleted).ToListAsync();
            if (links.Count == 0) return;
            var roleIds = links.Select(x => x.RoleId).Distinct().ToList();
            var roles = (await db.Queryable<SysRole>().Where(x => roleIds.Contains(x.Id)).ToListAsync()).ToDictionary(x => x.Id);
            var remaining = await db.Queryable<SysUserOrg>()
                .Where(x => x.UserId == removed.UserId && x.Id != removed.Id && !x.IsDeleted).ToListAsync();
            var repo = sp.GetRequiredService<IRepository<SysUserOrgRole>>();
            foreach (var link in links)
            {
                if (!roles.TryGetValue(link.RoleId, out var role)) continue;
                var roleOrgs = await SysRoleOrganizations.GetOrgCodesAsync(db, role.Id);
                var global = roleOrgs.Contains(IHasOrg.Global, StringComparer.Ordinal);
                var stillCovered = global
                    ? remaining.Count > 0
                    : remaining.Any(member => roleOrgs.Contains(member.OrgId, StringComparer.Ordinal));
                if (stillCovered) continue;
                if (!global)
                    await SysUserOrgRoleRules.OnSavingAsync(link, DataAction.Delete, sp);
                else
                    await UserOrgAuthorizationRules.AuditAsync(removed, $"全局角色随最后的组织删除: {link.RoleId}", sp);
                await repo.HardDeleteAsync(link);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 用户组：只聚合人员，权限仍然只挂在角色上（组 → 角色 → Cmd 权限码）。
    /// 用户组必须属于一个登录组织；成员必须已加入该组织。
    /// 角色与数据范围绑定到本组，仅在当前会话组织内生效。
    /// </summary>
    [Table("SYS_USER_GROUP")]
    [BusinessRules(typeof(SysUserGroupRules))]
    public partial class SysUserGroup : BaseEntity
    {
        [Required]
        [MaxLength(100)]
        [Display(Name = "用户组编码")]
        [NotDuplicate(ErrorMessage = "用户组编码不能重复")]
        public partial string GroupCode { get; set; }

        [Required]
        [MaxLength(100)]
        [Display(Name = "用户组名称")]
        public partial string GroupName { get; set; }

        [ManagedProperty(DefaultValue = true)]
        [Display(Name = "是否启用")]
        public partial bool IsEnabled { get; set; }

        /// <summary>
        /// 所属组织编码，与 <see cref="SysUserOrg.OrgId"/> 同值域。不能为空。
        /// 不实现 IHasOrg：组不能被会话组织的查询过滤器隐藏。
        /// </summary>
        [Required]
        [MaxLength(64)]
        [Display(Name = "所属组织")]
        public partial string? OrgId { get; set; }

        public partial List<SysUserGroupScope> Scopes { get; }

        [MaxLength(500)]
        [Display(Name = "说明")]
        public partial string? Description { get; set; }

        // 列表统计：只读、不落库（无 setter，ORM 不映射；也不会从提交的 JSON 反序列化）。查询后按本页组 Id 批量聚合，用 LoadProperty 填入

        [Display(Name = "数据范围")]
        public partial string ScopeNames { get; }

        public partial string ScopeCodes { get; }

        [Display(Name = "组员数")]
        public partial int MemberCount { get; }

        [Display(Name = "角色数")]
        public partial int RoleCount { get; }

        [Display(Name = "组长数")]
        public partial int OwnerCount { get; }

        public partial List<SysUserGroupMember> Members { get; }

        public partial List<SysUserGroupRole> Roles { get; }
    }

    public static class SysUserGroupRules
    {
        public static async Task OnSavingAsync(SysUserGroup entity, DataAction action, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<SqlSugar.ISqlSugarClient>();
            var storedGroup = action is DataAction.Update or DataAction.Delete ? await db.Queryable<SysUserGroup>().InSingleAsync(entity.Id) : null;
            if (action != DataAction.Delete)
            {
                var org = storedGroup == null ? entity.OrgId : DirtyValue.Pick(entity, nameof(entity.OrgId), entity.OrgId, storedGroup.OrgId);
                var changingOrg = storedGroup != null && NormalizeOrgId(org) != NormalizeOrgId(storedGroup.OrgId);
                if (changingOrg)
                {
                    var guard = SysUserRules.Guard(sp);
                    if (guard != null) await guard.EnsureCanManageMembershipAsync(storedGroup!.OrgId!, false);
                    var hasMembers = await db.Queryable<SysUserGroupMember>().AnyAsync(x => x.GroupId == entity.Id && !x.IsDeleted);
                    var hasRoles = await db.Queryable<SysUserGroupRole>().AnyAsync(x => x.GroupId == entity.Id && !x.IsDeleted);
                    if (hasMembers || hasRoles)
                        throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("用户组已有用户成员或组角色，不能修改所属组织。");
                }
                await GroupScopeRules.ValidateAsync(org, sp);
                if (changingOrg)
                    await db.Deleteable<SysUserGroupScope>().Where(x => x.GroupId == entity.Id).ExecuteCommandAsync();
            }
            if (action is DataAction.Insert or DataAction.Copy)
            {
                entity.OrgId = NormalizeOrgId(entity.OrgId);
                return;
            }

            if (action == DataAction.Update)
            {
                if (!DirtyValue.IsDirty(entity, nameof(SysUserGroup.OrgId))) return;
                var stored = await sp.GetRequiredService<IRepository<SysUserGroup>>().FindAsync(entity.Id);
                if (stored == null) return;

                var orgId = NormalizeOrgId(entity.OrgId);
                entity.OrgId = orgId;
                if (orgId != null && orgId != NormalizeOrgId(stored.OrgId))
                    await Membership(sp).EnsureMembersFitOrgAsync(entity.Id, orgId);
                return;
            }

            if (action == DataAction.Delete)
            {
                var membership = Membership(sp);
                await membership.EnsureCanDeleteGroupAsync(entity.Id);
                await DetachAllAsync(entity.Id, sp, membership);
            }
        }

        public static string? NormalizeOrgId(string? orgId)
            => string.IsNullOrWhiteSpace(orgId) ? null : orgId.Trim();

        /// <summary>用户组由 RBAC 维护；取不到实现一律拒绝，不能无校验地改成员和角色。</summary>
        public static IUserGroupMembership Membership(IServiceProvider sp)
            => sp.GetService<IUserGroupMembership>()
               ?? throw new InvalidOperationException("用户组服务不可用，无法维护用户组。");

        /// <summary>删除组时移出全部成员并收回全部组角色，逐条写审计。</summary>
        private static async Task DetachAllAsync(long groupId, IServiceProvider sp, IUserGroupMembership membership)
        {
            var members = sp.GetRequiredService<IRepository<SysUserGroupMember>>();
            var roles = sp.GetRequiredService<IRepository<SysUserGroupRole>>();
            var memberIds = (await members.GetListAsync(m => m.GroupId == groupId)).Select(m => m.UserId).Distinct().ToArray();
            var roleIds = (await roles.GetListAsync(r => r.GroupId == groupId)).Select(r => r.RoleId).Distinct().ToArray();

            if (memberIds.Length > 0)
            {
                await members.HardDeleteAsync(m => m.GroupId == groupId);
                await membership.OnMembershipSavedAsync(groupId, Array.Empty<long>(), memberIds);
            }
            if (roleIds.Length > 0)
            {
                await roles.HardDeleteAsync(r => r.GroupId == groupId);
                await membership.OnGroupRolesSavedAsync(groupId, Array.Empty<long>(), roleIds);
            }
        }
    }
}

namespace ACL.SharedEntities
{
    [Table("SYS_USER_GROUP_SCOPE"), HardDelete, BusinessRules(typeof(GroupScopeRules))]
    public partial class SysUserGroupScope : BaseEntity
    {
        [ParentId]
        [Required, NotDuplicate(Group = "GroupNode")]
        public partial long GroupId { get; set; }
        public partial SysUserGroup? Group { get; set; }
        [Required, MaxLength(IHasOrg.MaxLength), NotDuplicate(Group = "GroupNode"), Display(Name = "组织节点")]
        public partial string NodeCode { get; set; }
    }
    public static class GroupScopeRules
    {
        public static async Task ValidateAsync(string? org, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<SqlSugar.ISqlSugarClient>();
            var eligible = OrganizationScopeNodes.Eligible(await db.Queryable<SysOrg>().ToListAsync(), org ?? "");
            if (eligible.Count == 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择有效登录组织和数据范围。");
            var guard = SysUserRules.Guard(sp);
            if (guard != null)
            {
                await guard.EnsureCanManageMembershipAsync(org!, false);
            }
        }
        public static async Task OnSavingAsync(SysUserGroupScope entity, DataAction action, IServiceProvider sp)
        {
            var db = sp.GetRequiredService<SqlSugar.ISqlSugarClient>();
            var stored = action is DataAction.Update or DataAction.Delete ? await db.Queryable<SysUserGroupScope>().InSingleAsync(entity.Id) : null;
            var parent = stored == null ? entity.GroupId : DirtyValue.Pick(entity, nameof(entity.GroupId), entity.GroupId, stored.GroupId);
            if (stored != null && parent != stored.GroupId)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("不能更换范围所属用户组。");
            var group = await db.Queryable<SysUserGroup>().Where(x => x.Id == parent && !x.IsDeleted).FirstAsync()
                ?? throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请先保存用户组。");
            await ValidateAsync(group.OrgId, sp);
            if (action != DataAction.Delete)
            {
                var code = (stored == null ? entity.NodeCode : DirtyValue.Pick(entity, nameof(entity.NodeCode), entity.NodeCode, stored.NodeCode))?.Trim();
                var eligible = OrganizationScopeNodes.Selectable(await db.Queryable<SysOrg>().ToListAsync(), group.OrgId!);
                if (string.IsNullOrEmpty(code) || !eligible.Contains(code))
                    throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择本组织内启用的组织节点。");
                var guard = SysUserRules.Guard(sp);
                if (guard != null) await guard.EnsureCanManageMembershipAsync(code, false);
                if (await db.Queryable<SysUserGroupScope>().AnyAsync(x => x.GroupId == parent && x.NodeCode == code && x.Id != entity.Id && !x.IsDeleted))
                    throw new ACLPlugins.Abstractions.Routing.DuplicateException("该节点已在组范围内。");
                entity.NodeCode = code;
            }
            var current = sp.GetService<ICurrentUserService>();
            await db.Insertable(new SysRbacAuditLog {
                Id = EntityRuntime.NextLongId(), BatchId = EntityRuntime.NextLongId(),
                ChangeType = RbacAuditChangeType.GroupScope, Operation = RbacAuditOperation.Changed,
                TargetId = group.Id, TargetCode = group.GroupCode, TargetName = group.GroupName,
                SubjectCode = $"{action}: {stored?.NodeCode} -> {entity.NodeCode}",
                OperatorId = current?.UserId ?? "system", OccurredAt = DateTime.UtcNow
            }).ExecuteCommandAsync();
            current?.InvalidatePermissions();
        }
    }
}

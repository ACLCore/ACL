using System.Text.Json.Serialization;
using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Threading.Tasks;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ACL.SharedEntities
{
    /// <summary>
    /// 用户组成员。中间表物理删除，同一组内同一用户只能出现一次。
    /// </summary>
    [Table("SYS_USER_GROUP_MEMBER")]
    [HardDelete]
    [BusinessRules(typeof(SysUserGroupMemberRules))]
    public partial class SysUserGroupMember : BaseEntity
    {
        [ParentId]
        [Required]
        [Display(Name = "所属用户组")]
        [NotDuplicate(Group = "GroupUser", ErrorMessage = "该用户已在此用户组中")]
        public partial long GroupId { get; set; }

        [JsonIgnore]
        public partial SysUserGroup? Group { get; set; }

        [RefId]
        [Required]
        [Display(Name = "成员用户")]
        [NotDuplicate(Group = "GroupUser")]
        public partial long UserId { get; set; }

        /// <summary>组长由管理员在用户组里指定；仅由 RBAC 服务改写，不随普通表格保存变更。</summary>
        [ManagedProperty(DefaultValue = UserGroupMemberType.Member)]
        [Display(Name = "组员类型")]
        public partial UserGroupMemberType MemberType { get; set; }

        [JsonIgnore]
        public partial SysUser? User { get; set; }

        [Ref(nameof(User), nameof(User.UserCode))]
        [Display(Name = "用户账号")]
        public partial string UserCode { get; }

        [Ref(nameof(User), nameof(User.UserName))]
        [Display(Name = "用户姓名")]
        public partial string UserName { get; }

        /// <summary>成员所在组织名称（顿号分隔）。非单路径投影，由页面批量装配。</summary>
        [NotMapped]
        [Display(Name = "所属组织")]
        public partial string? UserOrgIds { get; set; }

        [Ref(nameof(Group), nameof(Group.GroupCode))]
        [Display(Name = "用户组编码")]
        public partial string GroupCode { get; }

        [Ref(nameof(Group), nameof(Group.GroupName))]
        [Display(Name = "用户组名称")]
        public partial string GroupName { get; }

        [Ref(nameof(Group), nameof(Group.OrgId))]
        [Display(Name = "所属组织")]
        public partial string? GroupOrgId { get; }

        /// <summary>组所属组织；平台级组没有组织。</summary>
        [Computed]
        [Display(Name = "所属组织")]
        public string GroupOrgText => string.IsNullOrWhiteSpace(GroupOrgId) ? "平台级" : GroupOrgId!;

        [Ref(nameof(Group), nameof(Group.IsEnabled))]
        [Display(Name = "状态")]
        public partial bool GroupEnabled { get; }
    }

    /// <summary>进组就拿到组上的角色：校验、审计、缓存失效都交给 RBAC，取不到实现一律拒绝。</summary>
    public static class SysUserGroupMemberRules
    {
        public static async Task OnSavingAsync(SysUserGroupMember entity, DataAction action, IServiceProvider sp)
        {
            var membership = SysUserGroupRules.Membership(sp);

            if (action is DataAction.Insert or DataAction.Copy)
            {
                if (entity.GroupId <= 0) throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请选择要加入的用户组");
                await membership.EnsureCanJoinAsync(entity.GroupId, entity.UserId);
                await GrantGroupOrganizationAsync(sp, entity.GroupId, entity.UserId);
                await membership.OnMembershipSavedAsync(entity.GroupId, new[] { entity.UserId }, Array.Empty<long>());
                return;
            }

            var stored = await sp.GetRequiredService<IRepository<SysUserGroupMember>>().FindAsync(entity.Id);
            if (stored == null) return;

            if (action == DataAction.Delete)
            {
                await membership.OnMembershipSavedAsync(stored.GroupId, Array.Empty<long>(), new[] { stored.UserId });
                return;
            }

            if (action != DataAction.Update) return;
            var groupId = DirtyValue.Pick(entity, nameof(SysUserGroupMember.GroupId), entity.GroupId, stored.GroupId);
            var userId = DirtyValue.Pick(entity, nameof(SysUserGroupMember.UserId), entity.UserId, stored.UserId);
            if (groupId == stored.GroupId && userId == stored.UserId) return;

            await membership.EnsureCanJoinAsync(groupId, userId);
            await GrantGroupOrganizationAsync(sp, groupId, userId);
            await membership.OnMembershipSavedAsync(stored.GroupId, Array.Empty<long>(), new[] { stored.UserId });
            await membership.OnMembershipSavedAsync(groupId, new[] { userId }, Array.Empty<long>());
        }

        /// <summary>还没有任何登录组织的用户，进组时补上该组所属组织。</summary>
        private static async Task GrantGroupOrganizationAsync(IServiceProvider sp, long groupId, long userId)
        {
            var group = await sp.GetRequiredService<IRepository<SysUserGroup>>().FindAsync(groupId);
            if (group == null || string.IsNullOrWhiteSpace(group.OrgId)) return;
            await UserOrgAffiliation.GrantWhenUnaffiliatedAsync(sp, userId, new[] { group.OrgId.Trim() });
        }
    }
}

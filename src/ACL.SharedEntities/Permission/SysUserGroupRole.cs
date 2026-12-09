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
    /// 用户组 → 角色。组成员经此继承角色上的 Cmd 权限；中间表物理删除。
    /// </summary>
    [Table("SYS_USER_GROUP_ROLE")]
    [HardDelete]
    [BusinessRules(typeof(SysUserGroupRoleRules))]
    public partial class SysUserGroupRole : BaseEntity
    {
        [ParentId]
        [Required]
        [Display(Name = "所属用户组")]
        [NotDuplicate(Group = "GroupRole", ErrorMessage = "该角色已分配给此用户组")]
        public partial long GroupId { get; set; }

        [JsonIgnore]
        public partial SysUserGroup? Group { get; set; }

        [RefId]
        [Required]
        [Display(Name = "角色")]
        [NotDuplicate(Group = "GroupRole")]
        public partial long RoleId { get; set; }

        [JsonIgnore]
        public partial SysRole? Role { get; set; }

        [Ref(nameof(Role), nameof(Role.RoleCode))]
        [Display(Name = "角色编码")]
        public partial string RoleCode { get; }

        [Ref(nameof(Role), nameof(Role.RoleName))]
        [Display(Name = "角色名称")]
        public partial string RoleName { get; }

        [Ref(nameof(Group), nameof(Group.GroupCode))]
        [Display(Name = "组编码")]
        public partial string GroupCode { get; }

        [Ref(nameof(Group), nameof(Group.GroupName))]
        [Display(Name = "组名称")]
        public partial string GroupName { get; }

        [Ref(nameof(Group), nameof(Group.IsEnabled))]
        [Display(Name = "状态")]
        public partial bool GroupEnabled { get; }
    }

    public static class SysUserGroupRoleRules
    {
        public static async Task OnSavingAsync(SysUserGroupRole entity, DataAction action, IServiceProvider sp)
        {
            var membership = SysUserGroupRules.Membership(sp);

            if (action is DataAction.Insert or DataAction.Copy)
            {
                await membership.EnsureRoleAssignableAsync(entity.GroupId, entity.RoleId);
                await membership.OnGroupRolesSavedAsync(entity.GroupId, new[] { entity.RoleId }, Array.Empty<long>());
                return;
            }

            var stored = await sp.GetRequiredService<IRepository<SysUserGroupRole>>().FindAsync(entity.Id);
            if (stored == null) return;

            if (action == DataAction.Delete)
            {
                await membership.OnGroupRolesSavedAsync(stored.GroupId, Array.Empty<long>(), new[] { stored.RoleId });
                return;
            }

            if (action != DataAction.Update) return;
            var groupId = DirtyValue.Pick(entity, nameof(SysUserGroupRole.GroupId), entity.GroupId, stored.GroupId);
            var roleId = DirtyValue.Pick(entity, nameof(SysUserGroupRole.RoleId), entity.RoleId, stored.RoleId);
            if (groupId == stored.GroupId && roleId == stored.RoleId) return;

            await membership.EnsureRoleAssignableAsync(groupId, roleId);
            await membership.OnGroupRolesSavedAsync(stored.GroupId, Array.Empty<long>(), new[] { stored.RoleId });
            await membership.OnGroupRolesSavedAsync(groupId, new[] { roleId }, Array.Empty<long>());
        }
    }
}

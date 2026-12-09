using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Commands;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Commands
{
    /// <summary>
    /// 管理员在组成员页签把选中用户设为组主。按 UserId 提交，表格临时行号 row_* 不能当主键。
    /// 人还不在组里时服务端会先写入再标成组主。
    /// </summary>
    [Command(
        Label = "设为组长",
        Icon = "fluent:crown-24-regular",
        Appearance = "stealth",
        PermissionCode = PermissionCodes.GroupMemberSetOwner)]
    public sealed class SetGroupOwnerHandler : ViewCommandHandler<GroupOwnerRequest, object>
    {
        private readonly IUserGroupAppService _groups;

        public SetGroupOwnerHandler(IUserGroupAppService groups)
        {
            _groups = groups;
        }

        protected override Task<object?> ExecuteCoreAsync(GroupOwnerRequest? data, ViewCommandArgs args)
            => GroupOwnerCommand.ApplyAsync(_groups, data, args, UserGroupMemberType.Owner, "设为组长");
    }

    /// <summary>
    /// 管理员取消组长。组里最后一名组长不能取消。
    /// </summary>
    [Command(
        Label = "取消组长",
        Icon = "fluent:crown-subtract-24-regular",
        Appearance = "stealth",
        PermissionCode = PermissionCodes.GroupMemberSetOwner)]
    public sealed class UnsetGroupOwnerHandler : ViewCommandHandler<GroupOwnerRequest, object>
    {
        private readonly IUserGroupAppService _groups;

        public UnsetGroupOwnerHandler(IUserGroupAppService groups)
        {
            _groups = groups;
        }

        protected override Task<object?> ExecuteCoreAsync(GroupOwnerRequest? data, ViewCommandArgs args)
            => GroupOwnerCommand.ApplyAsync(_groups, data, args, UserGroupMemberType.Member, "取消组长");
    }

    public sealed class GroupOwnerRequest
    {
        public long GroupId { get; set; }
        public List<long>? UserIds { get; set; }
    }

    internal static class GroupOwnerCommand
    {
        public static async Task<object?> ApplyAsync(
            IUserGroupAppService groups,
            GroupOwnerRequest? data,
            ViewCommandArgs args,
            UserGroupMemberType type,
            string actionName)
        {
            var groupId = data?.GroupId ?? 0;
            var userIds = (data?.UserIds ?? new List<long>()).Where(id => id > 0).Distinct().ToList();
            // 没带对象时退回工具栏默认的主键数组（已保存行的成员表 Id，这里不用）
            if (userIds.Count == 0) return CommandResult.Fail("请先选择组员");
            if (groupId <= 0) return CommandResult.Fail("请先选择用户组");

            foreach (var userId in userIds)
            {
                await groups.SetMemberTypeAsync(groupId, userId, type);
            }

            return CommandResult.Refresh($"{userIds.Count} 人已{actionName}");
        }
    }
}

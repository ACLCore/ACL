using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Commands;
using ACLPlugins.Core.Rbac.Services;

namespace ACLPlugins.Core.Rbac.Commands
{
    /// <summary>
    /// 组成员「添加成员」：查找弹窗多选的用户 Id 一次事务加入。
    /// 返回实际加入的人和逐条被拒的原因。
    /// </summary>
    [Command(
        Label = "添加组员",
        Icon = "fluent:person-add-24-regular",
        Appearance = "stealth",
        PermissionCode = "CMD.Core.Rbac.SysUserGroupMember.Add")]
    public sealed class AddGroupMembersHandler : ViewCommandHandler<AddGroupMembersRequest, object>
    {
        private readonly IUserGroupAppService _groups;

        public AddGroupMembersHandler(IUserGroupAppService groups)
        {
            _groups = groups;
        }

        protected override async Task<object?> ExecuteCoreAsync(AddGroupMembersRequest? data, ViewCommandArgs args)
        {
            if (data == null || data.GroupId <= 0) return CommandResult.Fail("请先选择用户组");

            if ((data.UserIds?.Count ?? 0) == 0) return CommandResult.Fail("请先选择用户");

            var result = await _groups.AddMembersBatchAsync(data.GroupId, data.UserIds);
            return result.ToCommandResult("人");
        }
    }

    public sealed class AddGroupMembersRequest
    {
        public long GroupId { get; set; }
        public List<long>? UserIds { get; set; }
    }
}

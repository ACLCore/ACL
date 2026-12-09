using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Commands;
using ACLPlugins.Core.Rbac.Services;

namespace ACLPlugins.Core.Rbac.Commands
{
    /// <summary>组角色「分配角色」：多选角色一次提交，同一批次审计、失效组内成员缓存。</summary>
    [Command(
        Label = "分配角色",
        Icon = "fluent:shield-add-24-regular",
        Appearance = "stealth",
        PermissionCode = "CMD.Core.Rbac.SysUserGroupRole.Add")]
    public sealed class AssignGroupRolesHandler : ViewCommandHandler<AssignGroupRolesRequest, object>
    {
        private readonly IUserGroupAppService _groups;

        public AssignGroupRolesHandler(IUserGroupAppService groups)
        {
            _groups = groups;
        }

        protected override async Task<object?> ExecuteCoreAsync(AssignGroupRolesRequest? data, ViewCommandArgs args)
        {
            if (data == null || data.GroupId <= 0) return CommandResult.Fail("请先选择用户组");
            if ((data.RoleIds?.Count ?? 0) == 0) return CommandResult.Fail("请先选择角色");

            var result = await _groups.AssignRolesBatchAsync(data.GroupId, data.RoleIds!);
            return result.ToCommandResult("个角色");
        }
    }

    public sealed class AssignGroupRolesRequest
    {
        public long GroupId { get; set; }
        public List<long>? RoleIds { get; set; }
    }
}

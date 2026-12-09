using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Core.Rbac.Services;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac.Controllers
{
    [ApiRoute(BasePath = "/api/rbac", Name = "RbacEffectiveAccess", Description = "用户有效角色与权限（排障）")]
    public class EffectiveAccessController : ApiEndpoint
    {
        private IEffectiveAccessService? _service;

        private IUserGroupAppService? _groups;

        private IEffectiveAccessService Service => _service ??= GetService<IEffectiveAccessService>();

        private IUserGroupAppService Groups => _groups ??= GetService<IUserGroupAppService>();

        public EffectiveAccessController() { }

        public EffectiveAccessController(IEffectiveAccessService service)
        {
            _service = service;
        }

        /// <summary>按用户 Id 或账号查看有效角色（直接 / 经哪个用户组）与权限码来源。只读。</summary>
        [ApiFunction(Route = "/effective-access", Method = "GET",
            Description = "查看用户有效角色与权限来源",
            Permission = PermissionCodes.UserViewEffectiveAccess)]
        public async Task<ApiResponse<EffectiveAccessReport>> EffectiveAccess(string user)
        {
            if (string.IsNullOrWhiteSpace(user))
            {
                return Fail<EffectiveAccessReport>("请提供用户 Id 或账号", KnownErrorCodes.InvalidInput);
            }

            var report = await Service.GetAsync(user);
            return report == null
                ? Fail<EffectiveAccessReport>($"用户 [{user}] 不存在", KnownErrorCodes.UserNotFound)
                : Ok(report);
        }

        /// <summary>用户所在的用户组（只读，含停用组）。用户详情「所属组」页签用。</summary>
        [ApiFunction(Route = "/user-groups", Method = "GET",
            Description = "查看用户所属用户组",
            Permission = PermissionCodes.UserView)]
        public async Task<ApiResponse<List<UserGroupSummary>>> UserGroups(string userId)
        {
            if (!long.TryParse(userId, out var id) || id <= 0)
            {
                return Fail<List<UserGroupSummary>>("请提供用户 Id", KnownErrorCodes.InvalidInput);
            }
            return Ok(await Groups.GetGroupsOfUserAsync(id));
        }

        /// <summary>带着某个角色的用户组（只读）。角色详情页签用。</summary>
        [ApiFunction(Route = "/role-groups", Method = "GET",
            Description = "查看带有该角色的用户组",
            Permission = PermissionCodes.RoleView)]
        public async Task<ApiResponse<List<UserGroupSummary>>> RoleGroups(string roleId)
        {
            if (!long.TryParse(roleId, out var id) || id <= 0)
            {
                return Fail<List<UserGroupSummary>>("请提供角色 Id", KnownErrorCodes.InvalidInput);
            }
            return Ok(await Groups.GetGroupsWithRoleAsync(id));
        }
    }
}

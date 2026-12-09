using System;
using System.Linq;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Security;
using ACLPlugins.Commands;
using ACLPlugins.Security;
using SqlSugar;

namespace ACLPlugins.Core.Users.Commands
{
    /// <summary>
    /// 用户管理「重置密码」：管理员给选中用户设一个新密码，可同时要求其下次登录必须改密。
    /// 复杂度由 <see cref="IUserService.ResetPasswordAsync(string, string, bool)"/> 按系统参数校验；
    /// 防越权与逐行维护同一套：人要在操作人管理范围内，组织管理员不能动自己和超级管理员。
    /// </summary>
    [Command(
        Label = "重置密码",
        Icon = "fluent:key-reset-20-regular",
        Appearance = "stealth",
        PermissionCode = PermissionCodes.UserResetPassword)]
    public sealed class ResetUserPasswordHandler : ViewCommandHandler<ResetUserPasswordRequest, object>
    {
        private readonly ISqlSugarClient _db;
        private readonly IUserService _users;
        private readonly ICurrentUserService? _currentUser;
        private readonly IOrgMembershipGuard? _guard;

        public ResetUserPasswordHandler(
            ISqlSugarClient db,
            IUserService users,
            ICurrentUserService? currentUser = null,
            IOrgMembershipGuard? guard = null)
        {
            _db = db;
            _users = users;
            _currentUser = currentUser;
            _guard = guard;
        }

        protected override async Task<object?> ExecuteCoreAsync(ResetUserPasswordRequest? data, ViewCommandArgs args)
        {
            var userId = data?.UserId > 0 ? data.UserId : args.SelectedIds.FirstOrDefault();
            if (userId <= 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请先选择要重置密码的用户");

            var newPassword = data?.NewPassword ?? string.Empty;
            if (string.IsNullOrWhiteSpace(newPassword))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请输入新密码");

            // 守卫缺失时只放行全局管理员
            var guard = OrgMembershipGuards.Require(_guard, _currentUser);
            if (guard != null)
            {
                await guard.EnsureCanManageUserAsync(userId);
            }

            var user = await _db.Queryable<SysUser>()
                .Where(u => u.Id == userId && u.IsDeleted == false)
                .FirstAsync();
            if (user == null)
                throw new ACLPlugins.Abstractions.Routing.NotFoundException("用户不存在");

            var result = await _users.ResetPasswordAsync(user.UserCode, newPassword, data?.MustChangePassword ?? false);
            if (!result.IsSuccess)
                throw new InvalidOperationException(result.ErrorMessage ?? "重置密码失败");

            return new { userId, userCode = user.UserCode, mustChangePassword = data?.MustChangePassword ?? false };
        }
    }

    public sealed class ResetUserPasswordRequest
    {
        public long UserId { get; set; }
        public string? NewPassword { get; set; }
        public bool MustChangePassword { get; set; }
    }
}

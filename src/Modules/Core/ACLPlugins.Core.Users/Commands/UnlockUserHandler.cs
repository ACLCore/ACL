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
    /// 用户管理「解锁」：清除密码连续输错导致的锁定与失败计数。
    /// 防越权与逐行维护同一套：人要在操作人管理范围内。
    /// </summary>
    [Command(
        Label = "解锁",
        Icon = "fluent:lock-open-20-regular",
        Appearance = "stealth",
        PermissionCode = PermissionCodes.UserUnlock)]
    public sealed class UnlockUserHandler : ViewCommandHandler<UnlockUserRequest, object>
    {
        private readonly ISqlSugarClient _db;
        private readonly IUserService _users;
        private readonly ICurrentUserService? _currentUser;
        private readonly IOrgMembershipGuard? _guard;

        public UnlockUserHandler(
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

        protected override async Task<object?> ExecuteCoreAsync(UnlockUserRequest? data, ViewCommandArgs args)
        {
            var userId = data?.UserId > 0 ? data.UserId : args.SelectedIds.FirstOrDefault();
            if (userId <= 0)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("请先选择要解锁的用户");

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

            var wasLocked = user.LockoutUntil.HasValue && user.LockoutUntil.Value > DateTime.UtcNow;
            var result = await _users.UnlockAsync(user.UserCode);
            if (!result.IsSuccess)
                throw new InvalidOperationException(result.ErrorMessage ?? "解锁失败");

            return new { userId, userCode = user.UserCode, wasLocked };
        }
    }

    public sealed class UnlockUserRequest
    {
        public long UserId { get; set; }
    }
}

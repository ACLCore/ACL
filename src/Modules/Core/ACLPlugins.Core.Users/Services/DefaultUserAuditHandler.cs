using System.Threading.Tasks;
using ACLPlugins.Abstractions.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ACLPlugins.Core.Users.Services
{
    /// <summary>
    /// 默认用户生命周期审计日志处理器。
    /// </summary>
    public class DefaultUserAuditHandler : IUserEventHandler
    {
        private readonly ILogger _logger;

        public DefaultUserAuditHandler(ILogger<DefaultUserAuditHandler>? logger = null)
        {
            _logger = logger ?? NullLogger<DefaultUserAuditHandler>.Instance;
        }

        public Task CreatedAsync(IUser user)
        {
            _logger.LogInformation("[UserAudit] 创建新用户: UserCode={UserCode}, UserName={UserName}, IsAdmin={IsAdmin}", user.UserCode, user.UserName, user.IsAdmin);
            return Task.CompletedTask;
        }

        public Task PasswordChangedAsync(IUser user)
        {
            _logger.LogInformation("[UserAudit] 用户密码已变更并自动轮换安全戳: UserCode={UserCode}", user.UserCode);
            return Task.CompletedTask;
        }

        public Task LoggedInAsync(IUser user, string loginProvider)
        {
            _logger.LogInformation("[UserAudit] 用户成功登录: UserCode={UserCode}, Provider={Provider}", user.UserCode, loginProvider);
            return Task.CompletedTask;
        }

        public Task ForceLoggedOutAsync(IUser user)
        {
            _logger.LogWarning("[UserAudit] 用户已被管理员强制踢下线: UserCode={UserCode}, NewSecurityStamp={Stamp}", user.UserCode, user.SecurityStamp);
            return Task.CompletedTask;
        }

        public Task ExpiredAsync(IUser user)
        {
            _logger.LogWarning("[UserAudit] 用户账号已到达截止时间并被自动拦截: UserCode={UserCode}, ExpireTime={ExpireTime}", user.UserCode, user.ExpireTime);
            return Task.CompletedTask;
        }
    }
}

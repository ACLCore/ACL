using ACLPlugins.Core.Framework;
using System;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Abstractions.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SqlSugar;

namespace ACLPlugins.Core.Users.Services
{
    /// <summary>
    /// 登录日志：订阅登录事件，每次尝试写一行 SYS_LOGIN_LOG。
    /// 只依赖事件接口，以后拆成独立审计插件时整个挪走即可。
    /// </summary>
    public sealed class LoginLogEventHandler : ILoginEventHandler
    {
        private readonly ISqlSugarClient _db;
        private readonly ILogger _logger;

        public LoginLogEventHandler(ISqlSugarClient db, ILogger<LoginLogEventHandler>? logger = null)
        {
            _db = db;
            _logger = (ILogger?)logger ?? NullLogger.Instance;
        }

        public Task LoggedInAsync(LoginContext context) => WriteAsync(context, true, null, null);

        public Task LoggingInFailedAsync(LoginContext context, string failCode, string reason) => WriteAsync(context, false, failCode, reason);

        private async Task WriteAsync(LoginContext c, bool success, string? failCode, string? failReason)
        {
            // 成功不写原因；失败时把只给日志看的细节（如 AD 子码）拼在对外提示后面。
            var reason = success ? null : string.IsNullOrEmpty(c.Detail) ? failReason : $"{failReason} [{c.Detail}]";
            var log = new SysLoginLog
            {
                Id = EntityRuntime.NextLongId(),
                UserId = c.UserId,
                UserCode = Truncate(c.UserCode, 128) ?? string.Empty,
                UserName = Truncate(c.UserName, 100),
                LoginTime = DateTime.UtcNow,
                ClientIp = Truncate(c.ClientIp, 64),
                UserAgent = Truncate(c.UserAgent, 512),
                Provider = Truncate(c.Provider, 32) ?? LoginProviders.Local,
                IsSuccess = success,
                FailCode = Truncate(failCode, 64),
                FailReason = Truncate(reason, 500),
                CreatedBy = c.UserCode
            };
            await _db.Insertable(log).ExecuteCommandAsync();
        }

        private static string? Truncate(string? value, int max)
            => value == null || value.Length <= max ? value : value[..max];
    }
}

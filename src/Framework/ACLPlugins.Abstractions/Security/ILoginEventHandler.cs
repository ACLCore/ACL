using System.Threading.Tasks;

namespace ACLPlugins.Abstractions.Security
{
    /// <summary>登录提供方名称。本地密码固定为 <see cref="Local"/>；外部提供方用各自的 <see cref="IExternalLoginProvider.Name"/>。</summary>
    public static class LoginProviders
    {
        public const string Local = "Local";
    }

    /// <summary>一次登录尝试的上下文，随登录事件传给各处理器。</summary>
    public sealed class LoginContext
    {
        /// <summary>登录框里输入的账号（原样，去首尾空格）。</summary>
        public string UserCode { get; init; } = string.Empty;
        /// <summary>本次认证走的提供方：<see cref="LoginProviders.Local"/> 或外部提供方名称（如 AD）。</summary>
        public string Provider { get; set; } = LoginProviders.Local;
        /// <summary>匹配到的系统用户；账号不存在时为空。</summary>
        public long? UserId { get; set; }
        public string? UserName { get; set; }
        public string? ClientIp { get; init; }
        public string? UserAgent { get; init; }
        /// <summary>只给日志/审计看的细节（例如 AD 结果码与子码），不回给前端。</summary>
        public string? Detail { get; set; }
    }

    /// <summary>
    /// 登录流程事件。登录服务只负责发事件；
    /// 登录日志、告警等都通过实现本接口挂上去，互不影响，也不用改登录代码。
    /// 处理器抛异常只记警告，不影响登录结果；锁定计数不走事件，仍由用户服务负责。
    /// </summary>
    public interface ILoginEventHandler
    {
        /// <summary>开始认证前（账号已解析、提供方已确定）。</summary>
        Task LoggingInAsync(LoginContext context) => Task.CompletedTask;
        /// <summary>登录失败（含账号不存在、禁用、密码错、提供方不可用等）。</summary>
        Task LoggingInFailedAsync(LoginContext context, string failCode, string reason) => Task.CompletedTask;
        /// <summary>账号处于锁定状态（本地锁定或外部提供方报告锁定）。随后仍会收到 <see cref="LoggingInFailedAsync"/>。</summary>
        Task IsLockedOutAsync(LoginContext context) => Task.CompletedTask;
        /// <summary>登录成功。</summary>
        Task LoggedInAsync(LoginContext context) => Task.CompletedTask;
    }
}

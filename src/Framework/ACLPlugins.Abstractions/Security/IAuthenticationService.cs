using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;

namespace ACLPlugins.Abstractions.Security
{
    /// <summary>
    /// 身份认证与安全登录服务抽象接口。
    /// </summary>
    public interface IAuthenticationService
    {
        /// <summary>
        /// 生成登录挑战凭证与一次性公钥
        /// </summary>
        (string PublicKeySpki, string EncryptedSessionId) GenerateChallenge(string userName);

        /// <summary>
        /// 执行密码登录认证（支持密文解密、防爆破锁定、哈希比对、AD 绑定与 Token 颁发）。
        /// 每次调用都会写一条登录日志；<paramref name="client"/> 提供 IP 与客户端标识。
        /// </summary>
        Task<ApiResponse<AuthLoginResult>> LoginAsync(string userCode, string password, string? encryptedSessionId, string? deviceId = null, LoginClientInfo? client = null);

        /// <summary>
        /// 登录页自助改密：密码已过期或被管理员标记“下次登录必须改密”时，用原密码换新密码。
        /// 原密码、新密码都用同一份登录挑战凭证加密；原密码错误与登录一样累计失败次数并触发锁定。
        /// 成功后不签发 Token，由调用方引导用新密码重新登录。
        /// </summary>
        Task<ApiResponse<bool>> ChangePasswordAtLoginAsync(string userCode, string cipherOldPassword, string cipherNewPassword, string encryptedSessionId, LoginClientInfo? client = null);
    }

    /// <summary>登录请求的来源信息，只用于登录日志。</summary>
    public sealed class LoginClientInfo
    {
        public string? Ip { get; init; }
        public string? UserAgent { get; init; }
    }

    /// <summary>
    /// 登录成功返回模型
    /// </summary>
    public class AuthLoginResult
    {
        public string AccessToken { get; set; } = string.Empty;
        public string RefreshToken { get; set; } = string.Empty;
        public string Token { get; set; } = string.Empty;
        public AuthUserInfo User { get; set; } = new();
        public List<string> Roles { get; set; } = new();

        /// <summary>当前会话组织。切组织后以新 token 里的值为准。</summary>
        public string CurrentOrgId { get; set; } = string.Empty;

        /// <summary>当前会话企业：会话组织自身或最近的上级公司。没有公司时为空，令牌不写该声明。</summary>
        public string CurrentEnterpriseId { get; set; } = string.Empty;

        /// <summary>用户可进入的组织。切组织不改这份名单。</summary>
        public List<string> OrgIds { get; set; } = new();
    }

    /// <summary>
    /// 认证用户信息
    /// </summary>
    public class AuthUserInfo
    {
        public string Id { get; set; } = string.Empty;
        public string UserCode { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public bool IsAdmin { get; set; }
    }
}

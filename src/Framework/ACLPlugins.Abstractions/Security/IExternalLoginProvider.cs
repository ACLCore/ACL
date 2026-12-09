using System.Threading;
using System.Threading.Tasks;

namespace ACLPlugins.Abstractions.Security
{
    public enum ExternalLoginStatus
    {
        Success,
        /// <summary>密码错误（AD 子码 52e）。计入本地锁定次数。</summary>
        InvalidCredentials,
        /// <summary>
        /// 外部账号不可用：停用、过期、须改密（AD 子码 533/532/701/773 等）。这些一般只在密码正确时返回，
        /// 所以对外提示与 <see cref="InvalidCredentials"/> 完全一样，但不计入本地锁定次数。
        /// </summary>
        AccountUnusable,
        /// <summary>外部账号已被锁定。单独提示，不计入本地锁定次数。</summary>
        Locked,
        /// <summary>连不上、证书不受信、配置错误等。不计入本地锁定次数。</summary>
        Unavailable
    }

    /// <param name="Detail">只写登录日志的细节，不回给前端。</param>
    public sealed record ExternalLoginResult(ExternalLoginStatus Status, string? Detail = null);

    /// <summary>
    /// 外部登录提供方。账号对应关系存在 SysUserLogin
    /// （LoginProvider = <see cref="Name"/>，ProviderKey = <see cref="NormalizeAccountAsync"/> 的结果）。
    /// 只认已绑定的账号，不自动建用户。用户插件只依赖本接口，不引用具体提供方的代码。
    /// </summary>
    public interface IExternalLoginProvider
    {
        /// <summary>提供方名称，与 SysUserLogin.LoginProvider 一致，例如 "AD"。</summary>
        string Name { get; }

        /// <summary>当前是否启用（通常读自己的站点设置节）。</summary>
        Task<bool> IsEnabledAsync();

        /// <summary>把登录框输入转成绑定键（ProviderKey）；返回空表示这个输入不属于本提供方。</summary>
        Task<string> NormalizeAccountAsync(string input);

        /// <summary>用绑定键和密码向外部系统认证。</summary>
        Task<ExternalLoginResult> AuthenticateAsync(string providerKey, string password, CancellationToken cancellationToken = default);
    }
}

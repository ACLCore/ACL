using System.Security.Claims;

namespace ACLPlugins.Security
{
    /// <summary>
    /// 当前已认证主体访问器，屏蔽 HTTP 与 Blazor 页面会话差异，统一提供 <see cref="ClaimsPrincipal"/>。
    /// </summary>
    public interface ICurrentPrincipalAccessor
    {
        /// <summary>未认证或无上下文时为 null。</summary>
        ClaimsPrincipal? Principal { get; }
    }
}

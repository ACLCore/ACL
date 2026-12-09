using System;
using System.Security.Claims;
using ACLPlugins.Security;
using Microsoft.AspNetCore.Http;

namespace ACLPlugins.Runtime.Security
{
    /// <summary>
    /// 默认主体访问器：HTTP 请求优先取 HttpContext.User，无 HttpContext 时（如 Blazor 页面会话）通过 <see cref="SetFallback"/> 委托获取。
    /// </summary>
    public sealed class CurrentPrincipalAccessor : ICurrentPrincipalAccessor
    {
        private readonly IHttpContextAccessor? _httpContextAccessor;
        private Func<ClaimsPrincipal?>? _fallback;

        public CurrentPrincipalAccessor(IHttpContextAccessor? httpContextAccessor = null)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public ClaimsPrincipal? Principal
        {
            get
            {
                var http = _httpContextAccessor?.HttpContext;
                if (http != null)
                {
                    return http.User;
                }

                return _fallback?.Invoke();
            }
        }

        public void SetFallback(Func<ClaimsPrincipal?> source) => _fallback = source;

        /// <summary>固定主体，供没有 HTTP 上下文也没有页面会话的场景使用（后台任务、测试）。</summary>
        public static CurrentPrincipalAccessor For(ClaimsPrincipal? principal)
        {
            var accessor = new CurrentPrincipalAccessor();
            accessor.SetFallback(() => principal);
            return accessor;
        }
    }
}

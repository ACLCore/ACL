using System.Diagnostics;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using Microsoft.AspNetCore.Http;

namespace ACLPlugins.Runtime.Errors
{
    public sealed class AclTraceMiddleware(RequestDelegate next)
    {
        public async Task InvokeAsync(HttpContext context)
        {
            // 入站传播已整体关掉（NoInboundTracePropagator），宿主若已为本请求起了 Activity，它必是本服务生成的根：用它（日志、/Error、响应体同一个号）。
            // 没有（无 listener）时自己起根 Activity。
            using var _ = Activity.Current is { Parent: null, ParentId: null } ? null : AclTrace.StartOperation("ACL.HttpRequest");
            await next(context);
        }
    }
}

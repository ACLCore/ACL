using System.Text.Json;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Json;
using ACLPlugins.Abstractions.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// 每个 HTTP 请求钉在一代 Shell 上：取租约、从该代容器开作用域、挂到 <see cref="HttpContext.RequestServices"/>。
    /// 请求后面解析到的容器、路由表、命令处理器都来自同一代；旧代要等租约归还后才释放。
    /// Blazor Host 转发服务不经本 Ambient，见 <see cref="ShellScopeHolder"/>。
    /// </summary>
    public class ShellMiddleware
    {
        private readonly RequestDelegate _next;

        public ShellMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context, IShellHost shellHost)
        {
            var generation = ActiveGeneration.Take(shellHost);
            if (generation.Shell == null)
            {
                await _next(context);
                return;
            }

            var lease = generation.Lease;
            if (lease == null)
            {
                await ApiErrorWriter.WriteAsync(context, ClientErrorMappers.Required(context.RequestServices),
                    "系统正在切换插件，请稍后重试", KnownErrorCodes.ServiceUnavailable, AclJsonDefaults.Options);
                return;
            }

            var shell = generation.Shell;

            // 长连接（Blazor 连接的 WebSocket）一开几个小时，不持租约，否则旧代无法退役。
            // 页面会话自己的插件作用域见 ShellScopeHolder。
            if (context.WebSockets.IsWebSocketRequest)
            {
                lease.Dispose();
                using var longLivedScope = shell.ServiceProvider.CreateScope();
                await RunAsync(context, longLivedScope.ServiceProvider);
                return;
            }

            using (lease)
            {
                var holder = context.RequestServices.GetRequiredService<ShellScopeHolder>();
                // Razor 组件预渲染虽是 HTTP 请求，但多个组件会并发执行异步生命周期，不能共用同一数据库连接。
                var isComponentEndpoint = context.GetEndpoint()?.Metadata
                    .GetMetadata<Microsoft.AspNetCore.Components.Endpoints.ComponentTypeMetadata>() != null;
                holder.Bind(shell, shareRequestScope: !isComponentEndpoint);
                if (isComponentEndpoint)
                {
                    await RunWithProviderAsync(context, ShellComponentPropertyActivator.CreateComponentServiceProvider(context.RequestServices, holder));
                    return;
                }
                await RunAsync(context, holder.Services);
            }
        }

        private async Task RunAsync(HttpContext context, IServiceProvider shellServices)
            => await RunWithProviderAsync(context, new CompositeServiceProvider(shellServices, context.RequestServices));

        private async Task RunWithProviderAsync(HttpContext context, IServiceProvider requestServices)
        {
            var originalServices = context.RequestServices;
            try
            {
                context.RequestServices = requestServices;
                ACLPlugins.Abstractions.AppServices.Current = requestServices;
                await _next(context);
            }
            finally
            {
                context.RequestServices = originalServices;
                ACLPlugins.Abstractions.AppServices.Current = null;
            }
        }
    }
}

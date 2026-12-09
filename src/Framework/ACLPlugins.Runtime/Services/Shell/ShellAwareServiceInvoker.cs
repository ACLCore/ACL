using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// 登记在 Shell 容器里的作用域标记。调用方的提供者能解析到它，说明已经是 Shell 作用域，不必再经 Holder。
    /// </summary>
    public sealed class ShellRequestScope
    {
    }

    /// <summary>
    /// 助手/Blazor 走 Host 作用域调用插件 ApiEndpoint 时，把 Shell 容器接上。
    /// HTTP 插件路由已经过 <see cref="ShellMiddleware"/>，这里补的是没有换 RequestServices 的那条路。
    /// </summary>
    public sealed class ShellAwareServiceInvoker : IServiceInvoker
    {
        private readonly IServiceInvoker _inner;

        public ShellAwareServiceInvoker(IServiceInvoker inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        public Task<object?> InvokeAsync(
            ApiFunctionInfo function,
            object?[] parameters,
            IServiceProvider serviceProvider)
        {
            // HTTP：RequestServices 已经是本请求钉住的 Shell 作用域。
            if (serviceProvider.GetService<ShellRequestScope>() != null)
                return _inner.InvokeAsync(function, parameters, serviceProvider);

            var holder = serviceProvider.GetService<ShellScopeHolder>();
            var effective = holder == null
                ? serviceProvider
                : new CompositeServiceProvider(holder.Services, serviceProvider);
            return _inner.InvokeAsync(function, parameters, effective);
        }
    }
}

using System;
using System.Collections.Concurrent;
using ACLPlugins.Abstractions.Services;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// <see cref="IShellServiceResolver"/> 的运行时实现：经当前页面会话的 <see cref="ShellScopeHolder"/>
    /// 返回 <see cref="ShellForwardingProxy{TService}"/> 代理，确保异步调用隔离操作作用域、插件重载时不串代。
    /// 代理实例在当前页面会话（Scoped）内按接口类型复用，会话销毁时随容器一起释放。
    /// </summary>
    internal sealed class ShellServiceResolver : IShellServiceResolver
    {
        private readonly ShellScopeHolder _holder;
        private readonly IServiceProvider _hostServices;
        private readonly ConcurrentDictionary<Type, object> _proxies = new();

        public ShellServiceResolver(ShellScopeHolder holder, IServiceProvider hostServices)
        {
            _holder = holder ?? throw new ArgumentNullException(nameof(holder));
            _hostServices = hostServices ?? throw new ArgumentNullException(nameof(hostServices));
        }

        public TService Resolve<TService>() where TService : class
        {
            EnsureInterface<TService>();
            if (_proxies.TryGetValue(typeof(TService), out var cached))
                return (TService)cached;

            var proxy = ShellServiceForwarding.CreateProxy<TService>(_holder, _hostServices);
            return (TService)_proxies.GetOrAdd(typeof(TService), proxy);
        }

        public TService? TryResolve<TService>() where TService : class
        {
            EnsureInterface<TService>();
            if (_proxies.TryGetValue(typeof(TService), out var cached))
                return (TService)cached;

            var proxy = ShellServiceForwarding.TryCreateProxy<TService>(_holder, _hostServices);
            if (proxy == null)
                return null;

            return (TService)_proxies.GetOrAdd(typeof(TService), proxy);
        }

        private static void EnsureInterface<TService>() where TService : class
        {
            if (!typeof(TService).IsInterface)
                throw new ArgumentException(
                    $"插件服务解析仅支持接口类型，不支持具体类 {typeof(TService).FullName}。",
                    nameof(TService));
        }
    }
}

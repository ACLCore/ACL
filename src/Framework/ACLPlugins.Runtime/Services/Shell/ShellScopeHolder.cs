using System;
using System.Diagnostics.CodeAnalysis;
using ACLPlugins.Runtime.Security;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// 宿主作用域（HTTP 请求或 Blazor 页面会话）内的插件作用域持有器，绑定后固定在同一代直至宿主作用域释放。
    /// HTTP 请求在租约下通过 <see cref="Bind"/> 绑定；Blazor 页面会话首次解析时绑定活动代，异步操作通过 <see cref="CreateOperationScope"/> 独立建作用域。
    /// </summary>
    public sealed class ShellScopeHolder : IDisposable
    {
        private readonly IShellHost _shellHost;
        private readonly ICurrentPrincipalAccessor? _hostPrincipal;
        private readonly object _gate = new();
        private ShellContext? _shell;
        private IServiceScope? _scope;
        private bool _bound;
        private bool _shareRequestScope;
        private bool _disposed;

        public ShellScopeHolder(IShellHost shellHost, ICurrentPrincipalAccessor? hostPrincipal = null)
        {
            _shellHost = shellHost;
            _hostPrincipal = hostPrincipal;
        }

        /// <summary>本作用域用的那一代；还没解析过插件服务时为 null。</summary>
        public ShellContext? Generation
        {
            get { lock (_gate) return _shell; }
        }

        /// <summary>插件已经重载，本作用域还在旧代上。页面会话据此整页刷新。</summary>
        public bool IsBehindActive => Generation is { } shell && !ReferenceEquals(shell, _shellHost.ActiveShell);

        /// <summary>HTTP 请求的作用域（经 <see cref="Bind"/> 绑定且共用请求作用域）：整个请求就是一次操作。</summary>
        public bool IsRequest
        {
            get { lock (_gate) return _bound && _shareRequestScope; }
        }

        public IServiceProvider Services
        {
            get
            {
                lock (_gate)
                {
                    ObjectDisposedException.ThrowIf(_disposed, this);
                    _scope ??= OpenScope(RequireShell());
                    return _scope.ServiceProvider;
                }
            }
        }

        /// <summary>还没有活动代时返回 false。</summary>
        public bool TryGetServices([NotNullWhen(true)] out IServiceProvider? services)
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_scope == null && BindActive() is { } shell)
                    _scope = OpenScope(shell);
                services = _scope?.ServiceProvider;
                return services != null;
            }
        }

        /// <summary>
        /// 一次操作（命令、组件对插件服务的一次异步调用）自己的插件作用域：和页面会话同一代、同一身份，但数据库客户端、工作单元等作用域服务
        /// 不与页面会话里同时进行的其它操作共用。调用方在操作结束时释放。
        /// </summary>
        public IServiceScope CreateOperationScope()
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return OpenScope(RequireShell());
            }
        }

        /// <summary>
        /// 把本作用域绑到调用方已取到租约的那一代。
        /// 绑定之前按活动代开的作用域在这里换掉：认证校验安全戳时那次解析早于 HttpContext.User 赋值，
        /// 会把组织/企业过滤器按匿名写死并缓存。
        /// </summary>
        public void Bind(ShellContext shell, bool shareRequestScope = true)
        {
            ArgumentNullException.ThrowIfNull(shell);
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_bound)
                {
                    if (!ReferenceEquals(_shell, shell))
                        throw new InvalidOperationException("同一个作用域不能换代。");
                    return;
                }

                _scope?.Dispose();
                _scope = null;
                _shell = shell;
                _bound = true;
                _shareRequestScope = shareRequestScope;
            }
        }

        /// <summary>
        /// Host 作用域与 Shell 作用域唯一的对接点，身份也在这里过去：
        /// 否则插件里的 ICurrentUserService 在 Blazor 页面会话中永远认不出登录用户。
        /// </summary>
        private IServiceScope OpenScope(ShellContext shell)
        {
            var scope = shell.ServiceProvider.CreateScope();
            if (_hostPrincipal != null && scope.ServiceProvider.GetService<ICurrentPrincipalAccessor>() is CurrentPrincipalAccessor shellAccessor)
                shellAccessor.SetFallback(() => _hostPrincipal.Principal);
            return scope;
        }

        private ShellContext? BindActive() => _shell ??= _shellHost.ActiveShell;

        internal const string NotReadyMessage = "Shell 尚未就绪，无法解析插件服务。";

        private ShellContext RequireShell() =>
            BindActive() ?? throw new InvalidOperationException(NotReadyMessage);

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                _scope?.Dispose();
                _scope = null;
            }
        }
    }
}

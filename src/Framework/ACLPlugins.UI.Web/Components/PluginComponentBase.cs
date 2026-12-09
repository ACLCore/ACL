using ACLPlugins.Abstractions.Services;
using Microsoft.AspNetCore.Components;

namespace ACLPlugins.UI.Web.Components
{
    /// <summary>
    /// 插件 Blazor 组件基类：通过 <see cref="ShellService{TService}"/> / <see cref="TryShellService{TService}"/>
    /// 直接从当前代插件 Shell 获取带操作作用域隔离的接口代理，无需在 Host 中手工登记业务转发。
    /// </summary>
    public abstract class PluginComponentBase : ComponentBase
    {
        [Inject]
        private IShellServiceResolver ShellServices { get; set; } = default!;

        /// <summary>获取必选插件服务接口代理。</summary>
        protected TService ShellService<TService>() where TService : class
            => ShellServices.Resolve<TService>();

        /// <summary>获取可选插件服务接口代理；插件未启用或未注册该服务时返回 <c>null</c>。</summary>
        protected TService? TryShellService<TService>() where TService : class
            => ShellServices.TryResolve<TService>();
    }
}

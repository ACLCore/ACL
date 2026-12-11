using ACLPlugins.Abstractions.Security;
using ACLPlugins.Abstractions.UI;
using ACLPlugins.Core;
using ACLPlugins.Host.Services;
using ACLPlugins.Runtime.Services.Shell;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Host.Extensions
{
    /// <summary>转发宿主 C# 服务需要直接注入的插件接口。</summary>
    public static class HostShellForwardingExtensions
    {
        public static IServiceCollection AddHostShellForwarding(this IServiceCollection services)
        {
            services.AddShellServiceForwarding();

            services.ForwardShellScoped<IUserService>();
            services.ForwardShellScoped<ICurrentUserService>();
            services.ForwardShellScoped<ICustomMenuCatalogStore>();

            // 未启用 AI 助手插件时使用空面板
            services.AddScoped<IEmbeddedChatPanel>(sp =>
            {
                var holder = sp.GetService<ShellScopeHolder>();
                return holder != null && holder.TryGetServices(out var shellServices)
                    ? shellServices.GetService<IEmbeddedChatPanel>() ?? UnavailableEmbeddedChatPanel.Instance
                    : UnavailableEmbeddedChatPanel.Instance;
            });

            return services;
        }
    }
}

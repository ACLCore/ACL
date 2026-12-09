using ACLPlugins.Abstractions.Security;
using ACLPlugins.Abstractions.Time;
using ACLPlugins.Abstractions.UI;
using ACLPlugins.Content.Settings;
using ACLPlugins.Core;
using ACLPlugins.Host.Services;
using ACLPlugins.Notifications.Abstractions;
using ACLPlugins.Runtime.Services.Shell;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Host.Extensions
{
    /// <summary>
    /// 将 Host Blazor 页面会话与壳层服务依赖的插件接口契约显式转发到 Host DI。
    /// 仅转发真正被 Host 或插件 .razor 页面 @inject 消费的接口（禁止转发具体类）。
    /// </summary>
    public static class HostShellForwardingExtensions
    {
        public static IServiceCollection AddHostShellForwarding(this IServiceCollection services)
        {
            // 1. 认证与当前用户（Core.Users / Core.Rbac）
            services.ForwardShellScoped<IAuthenticationService>();
            services.ForwardShellScoped<IUserService>();
            services.ForwardShellScoped<ICurrentUserService>();

            // 2. 壳层菜单、站点设置与时区格式化（Core.Menus / Core.Foundation）
            services.ForwardShellScoped<ICustomMenuCatalogStore>();
            services.ForwardShellScoped<ISiteSettingsService>();
            services.ForwardShellScoped<ITimeZoneSelectListProvider>();
            services.ForwardShellScoped<ISiteTimeFormatter>();

            // 3. 通知渠道与站内信收件箱（Notifications）
            services.ForwardShellScoped<INotificationChannelSettingsService>();
            services.ForwardShellScoped<IInAppInboxService>();
            services.ForwardShellScoped<IInAppComposeService>();
            services.ForwardShellScoped<INotificationHtmlSanitizer>();

            // 4. 可选插件嵌入面板（缺失 AiAssistant 插件时回退为不可用占位实现）
            services.AddScoped<IEmbeddedChatPanel>(sp =>
            {
                var holder = sp.GetService<ShellScopeHolder>();
                return holder?.Services.GetService<IEmbeddedChatPanel>()
                    ?? UnavailableEmbeddedChatPanel.Instance;
            });

            return services;
        }
    }
}

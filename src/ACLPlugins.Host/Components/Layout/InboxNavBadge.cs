using ACLPlugins.Core;
using ACLPlugins.Notifications.Abstractions;
using ACLPlugins.Runtime.Services;
using ACLPlugins.Runtime.Services.Shell;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Host.Components.Layout;

/// <summary>
/// 站内信未读数。只在通知插件已加载且当前用户能查看收件箱时查询，插件缺失时不抛到布局。
/// </summary>
internal static class InboxNavBadge
{
    public static bool IsInbox(MenuNode node)
        => string.Equals(node.Code, CustomMenuCatalog.InAppInboxModuleCode, StringComparison.OrdinalIgnoreCase)
           || string.Equals(node.Path?.TrimEnd('/'), "/inbox", StringComparison.OrdinalIgnoreCase);

    public static async Task<int?> TryCountAsync(IServiceProvider services)
    {
        try
        {
            var shell = services.GetService<IShellHost>();
            var plugins = shell?.ActiveShell?.LoadedPlugins;
            var loaded = plugins?.Any(plugin =>
                plugin.State == PluginState.Active
                && plugin.IsEnabled
                && (string.Equals(plugin.Id, "Notifications", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(plugin.Manifest?.Id, "Notifications", StringComparison.OrdinalIgnoreCase))) == true;
            if (!loaded)
                return null;

            var user = services.GetService<ICurrentUserService>();
            if (user == null || !await user.HasPermissionAsync(PermissionCodes.InboxView))
                return null;

            var inbox = services.GetService<ACLPlugins.Abstractions.Services.IShellServiceResolver>()?.TryResolve<IInAppInboxService>()
                        ?? services.GetService<IInAppInboxService>();
            if (inbox == null)
                return null;

            var userId = await inbox.TryResolveUserIdAsync(user.UserId);
            if (userId is not > 0)
                return null;
            return await inbox.CountUnreadAsync(userId.Value);
        }
        catch (ObjectDisposedException)
        {
            // Blazor 连接正在释放时，作用域已销毁，直接放弃本次徽章刷新。
            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "站内信未读数失败");
            return null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ACLPlugins.Abstractions;
using ACLPlugins.Runtime.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// 新一代 Shell 构建时按 Order 调各模块的 Configure（建表、一次性数据），再同步模块目录。
    /// 任何一个模块失败，这一代就不上线：热重载时继续用上一代，首次启动时 Host 起不来。
    /// </summary>
    public static class ShellModuleConfigurator
    {
        public static async Task ConfigureAsync(
            IServiceProvider serviceProvider,
            IReadOnlyList<IModuleStartup> moduleStartups,
            Func<IModuleStartup, PluginInfo?> pluginOf,
            bool isFirstShell,
            ILogger logger)
        {
            foreach (var startup in moduleStartups)
            {
                var plugin = pluginOf(startup);
                if (plugin != null && plugin.State != PluginState.Active)
                {
                    logger.LogWarning("Skipping configuration for failed plugin {PluginId}: {ErrorMessage}", plugin.Id, plugin.ErrorMessage);
                    continue;
                }

                try
                {
                    startup.Configure(serviceProvider);
                    logger.LogInformation("Successfully configured module startup {TypeName} with Order {Order}", startup.GetType().Name, startup.Order);

                    if (plugin?.StartupOptions.SyncCatalog == true)
                    {
                        using var syncScope = serviceProvider.CreateScope();
                        var catalogSync = syncScope.ServiceProvider.GetService<IModuleCatalogSync>();
                        if (catalogSync != null)
                        {
                            await catalogSync.SyncAssemblyAsync(startup.GetType().Assembly);
                            logger.LogInformation("Synced module catalog for {Assembly}", startup.GetType().Assembly.GetName().Name);
                        }
                    }
                }
                catch (Exception ex)
                {
                    logger.LogCritical(ex, "模块 {TypeName} 初始化失败，本代 Shell 不上线{Note}。{Hint}",
                        startup.GetType().Name, isFirstShell ? "，Host 停止启动" : "，继续使用上一代", ShellBuilder.DescribePluginFailure(ex));
                    throw;
                }
            }
        }
    }
}

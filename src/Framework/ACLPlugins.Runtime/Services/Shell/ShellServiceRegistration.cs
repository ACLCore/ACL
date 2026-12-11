using System;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.FluentUI.AspNetCore.Components;


namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>本代 Shell 的基础服务注册与 Host 服务桥接。</summary>
    internal static class ShellServiceRegistration
    {
        public static void Configure(IServiceCollection services, IServiceProvider rootProvider, IConfiguration configuration, ACLPlugins.Abstractions.Routing.IServiceRouter shellRouter)
        {
            // Host→Shell 单例：同一引用登记，Shell Dispose 不得释放 Host 拥有物。
            // 漏桥会导致插件命令构造失败（如分配权限缺 IClientErrorMapper）。
            services.BridgeHostSingleton<ILoggerFactory>(rootProvider);
            services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
            // Shell 全局配置仅桥接 Host appsettings；插件 config.json 不合并进 IConfiguration。
            services.AddSingleton<IConfiguration>(configuration);
            services.BridgeHostSingleton<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>(rootProvider);
            services.BridgeHostSingleton<ACLPlugins.Abstractions.Time.IClock>(rootProvider);
            services.BridgeHostSingleton<ACLPlugins.Data.Services.SqlSugarClientFactory>(rootProvider);
            services.BridgeHostSingleton<ACLPlugins.Data.Services.IFilterExpressionSelector>(rootProvider);
            services.BridgeHostSingleton<ACLPlugins.Abstractions.Routing.IClientErrorMapper>(rootProvider);
            services.BridgeHostSingleton<ACLPlugins.Abstractions.IEventPublisher>(rootProvider);
            services.BridgeHostSingleton<IHttpContextAccessor>(rootProvider);
            services.BridgeHostSingleton<ACLPlugins.Data.IIdGenerator>(rootProvider);
            services.BridgeHostSingleton<ACLPlugins.Abstractions.Security.IJwtTokenService>(rootProvider);
            services.BridgeHostSingleton<ACLPlugins.Core.IMenuModuleSource>(rootProvider);
            var dataProtection = rootProvider.GetService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>();
            if (dataProtection != null)
                services.AddSingleton(dataProtection);
            var distributedCache = rootProvider.GetService<Microsoft.Extensions.Caching.Distributed.IDistributedCache>();
            if (distributedCache != null)
                services.AddSingleton(distributedCache);
            var distributedLock = rootProvider.GetService<ACLPlugins.Abstractions.Locking.IDistributedLock>();
            if (distributedLock != null)
                services.AddSingleton(distributedLock);
            var redisServiceType = Type.GetType("ACLPlugins.Redis.IRedisService, ACLPlugins.Redis.Abstractions");
            if (redisServiceType != null)
            {
                var redisService = rootProvider.GetService(redisServiceType);
                if (redisService != null)
                    services.AddSingleton(redisServiceType, redisService);
            }

            // 标记「当前提供者已经是 Shell 作用域」，ShellAwareServiceInvoker 据此直接使用。
            services.AddScoped<ShellRequestScope>();

            ACLPlugins.Data.ServiceCollectionExtensions.AddDataSessionServices(services);
            services.AddScoped<ACLPlugins.Data.IDynamicDataRepository, ACLPlugins.Runtime.Services.DynamicDataRepository>();

            services.AddSingleton<ACLPlugins.UI.Definition.IGridLayoutRegistry, ACLPlugins.UI.Definition.GridLayoutRegistry>();
            services.AddSingleton<ACLPlugins.UI.Definition.DataSources.DataSourceRegistry>();
            services.AddScoped<ACLPlugins.UI.Definition.DataSources.DataSourceExecutor>();
            services.AddSingleton<ACLPlugins.UI.Definition.ClientMetaModel.ModulePageDefinitions>();
            services.AddSingleton<ACLPlugins.Security.IPermissionDependencyProvider, ACLPlugins.UI.Definition.DataSources.DataSourcePermissionProvider>();
            services.AddSingleton<ACLPlugins.Security.IPermissionImplications, ACLPlugins.Security.PermissionImplications>();
            // Shell 有自己的容器，Blazor 页面会话的身份进不来，由 ShellScopeHolder 接上 Host 侧同名服务。
            services.AddScoped<ACLPlugins.Security.ICurrentPrincipalAccessor, ACLPlugins.Runtime.Security.CurrentPrincipalAccessor>();

            // 当前插件版本的路由表与 JSON 配置
            services.AddSingleton(shellRouter);
            services.AddSingleton<ACLPlugins.Abstractions.Json.AclJsonDefaults.ShellJsonOptions>();

            // Host Blazor UI（Fluent Dialog 等）仅注册在 Host；插件命令经 BridgeHostScoped 转发解析。
            services.BridgeHostScoped<IDialogService>();
            services.BridgeHostScoped<ACLPlugins.Core.Components.IAclDrawerService>();

            ACLPlugins.Workflows.Abstractions.WorkflowServiceCollectionExtensions.AddWorkflowFallbackServices(services);
        }

    }
}

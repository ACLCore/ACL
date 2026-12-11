using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using ACLPlugins.Abstractions.Localization;
using ACLPlugins.Abstractions.Services;
using ACLPlugins.Runtime.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// 将插件容器中的服务转发到宿主 DI，供 Blazor 组件注入使用。
    /// </summary>
    public static class ShellServiceForwarding
    {
        public static IServiceCollection AddShellServiceForwarding(this IServiceCollection services)
        {
            services.TryAddScoped<ShellScopeHolder>();
            services.TryAddScoped<IShellServiceResolver, ShellServiceResolver>();
            services.TryAddSingleton<Microsoft.AspNetCore.Components.IComponentPropertyActivator, ShellComponentPropertyActivator>();
            return services;
        }

        /// <summary>将插件实现的 <typeparamref name="TService"/> 转发到宿主 DI。</summary>
        public static IServiceCollection ForwardShellScoped<TService>(this IServiceCollection services)
            where TService : class
        {
            services.AddShellServiceForwarding();
            if (typeof(TService).IsInterface)
                services.AddTransient<TService>(sp => CreateProxy<TService>(sp.GetRequiredService<ShellScopeHolder>(), sp));
            else
                services.AddTransient<TService>(ResolveFromShell<TService>);
            return services;
        }

        internal static TService CreateProxy<TService>(ShellScopeHolder holder, IServiceProvider hostServices)
            where TService : class
        {
            if (!holder.TryGetServices(out var shellServices))
                throw new InvalidOperationException(NotReadyOrLoadGap<TService>(hostServices));
            if (shellServices.GetService<IServiceProviderIsService>()?.IsService(typeof(TService)) == false)
                throw new InvalidOperationException(DescribeMissingShellService<TService>(hostServices));
            // DispatchProxy 不支持可回收程序集接口，直接从插件容器解析
            if (typeof(TService).Assembly.IsCollectible)
                return ResolveFromShell<TService>(shellServices, hostServices);
            return ShellForwardingProxy<TService>.Create(holder, hostServices);
        }

        private static readonly MethodInfo TryCreateProxyMethod =
            typeof(ShellServiceForwarding).GetMethod(nameof(TryCreateProxy), BindingFlags.NonPublic | BindingFlags.Static)!;

        private static readonly ConditionalWeakTable<Type, Func<ShellScopeHolder, IServiceProvider, object?>> DynamicProxyFactories = new();

        internal static TService? TryCreateProxy<TService>(ShellScopeHolder holder, IServiceProvider hostServices)
            where TService : class
        {
            if (!holder.TryGetServices(out var shellServices))
                return null;
            var isService = shellServices.GetService<IServiceProviderIsService>();
            if (isService != null ? !isService.IsService(typeof(TService)) : shellServices.GetService(typeof(TService)) == null)
                return null;
            if (typeof(TService).Assembly.IsCollectible)
                return shellServices.GetService<TService>();
            return ShellForwardingProxy<TService>.Create(holder, hostServices);
        }

        internal static object? TryCreateProxyDynamic(Type serviceType, ShellScopeHolder holder, IServiceProvider hostServices)
        {
            if (!serviceType.IsInterface || serviceType.IsGenericTypeDefinition)
                return null;

            var factory = DynamicProxyFactories.GetValue(serviceType, static type =>
            {
                var closed = TryCreateProxyMethod.MakeGenericMethod(type);
                return (Func<ShellScopeHolder, IServiceProvider, object?>)closed.CreateDelegate(
                    typeof(Func<ShellScopeHolder, IServiceProvider, object?>));
            });

            return factory(holder, hostServices);
        }

        /// <summary>将宿主单例实例共享给插件容器（不由插件容器释放）。</summary>
        public static IServiceCollection BridgeHostSingleton<TService>(
            this IServiceCollection shellServices, IServiceProvider host)
            where TService : class
        {
            shellServices.AddSingleton(host.GetRequiredService<TService>());
            return shellServices;
        }

        /// <summary>将宿主请求作用域内的服务共享给插件容器（如 Fluent <c>IDialogService</c>）。</summary>
        public static IServiceCollection BridgeHostScoped<TService>(this IServiceCollection shellServices)
            where TService : class
        {
            shellServices.AddScoped<TService>(shellSp =>
            {
                var hostUi = HostUiRequestServices.CurrentServices;
                if (hostUi != null)
                {
                    return hostUi.GetRequiredService<TService>();
                }

                var http = shellSp.GetService<IHttpContextAccessor>()?.HttpContext
                    ?? throw new InvalidOperationException(
                        $"无法解析 {typeof(TService).Name}：当前无 HTTP 请求上下文或 Blazor Host UI 作用域。");

                return http.RequestServices.GetRequiredService<TService>();
            });
            return shellServices;
        }

        public static TService ResolveFromShell<TService>(IServiceProvider hostServices)
            where TService : class
        {
            var holder = hostServices.GetRequiredService<ShellScopeHolder>();
            if (!holder.TryGetServices(out var shellServices))
                throw new InvalidOperationException(NotReadyOrLoadGap<TService>(hostServices));
            return ResolveFromShell<TService>(shellServices, hostServices);
        }

        internal static TService ResolveFromShell<TService>(IServiceProvider shellServices, IServiceProvider hostServices)
            where TService : class
            => shellServices.GetService<TService>()
               ?? throw new InvalidOperationException(DescribeMissingShellService<TService>(hostServices));

        private static string NotReadyOrLoadGap<TService>(IServiceProvider hostServices)
            => NotReadyOrLoadGap(typeof(TService), hostServices);

        private static string NotReadyOrLoadGap(Type serviceType, IServiceProvider hostServices)
        {
            var failed = hostServices.GetService<IShellSwitchLog>()?.Records.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(failed?.Error))
                return ShellScopeHolder.NotReadyMessage;
            return DescribeMissingShellService(serviceType, hostServices);
        }

        private static string DescribeMissingShellService<TService>(IServiceProvider hostServices)
            => DescribeMissingShellService(typeof(TService), hostServices);

        private static string DescribeMissingShellService(Type serviceType, IServiceProvider hostServices)
        {
            var detail = DescribeShellGap(serviceType, hostServices);
            var env = hostServices.GetService<IHostEnvironment>();
            if (env != null && !env.IsDevelopment())
            {
                hostServices.GetService<ILoggerFactory>()
                    ?.CreateLogger(typeof(ShellServiceForwarding))
                    .LogError("无法从 Shell 解析 {Service}。{Detail}", serviceType.FullName, detail);
                return DefaultClientErrorMapper.GenericMessage;
            }

            return detail;
        }

        private static string DescribeShellGap(Type serviceType, IServiceProvider hostServices)
        {
            var plugins = hostServices.GetService<IShellHost>()?.ActiveShell?.LoadedPlugins;
            if (FoundationIsActive(plugins))
                return Say("Shell 未注册 {0}。Core.Foundation 已在运行，但没有登记这个服务。", serviceType.FullName);

            return Say("核心基础插件未加载（Core.Foundation），无法解析 {0}。{1}", serviceType.FullName, DescribeFoundationGap(hostServices, plugins));
        }

        private static bool FoundationIsActive(IReadOnlyList<PluginInfo>? plugins) =>
            plugins?.Any(p =>
                p.State == PluginState.Active &&
                (IsFoundationPlugin(p.Id) || IsFoundationPlugin(p.Manifest.Id) ||
                 (p.PluginAssembly?.GetName().Name is { } name &&
                  name.Contains("Core.Foundation", StringComparison.OrdinalIgnoreCase)))) == true;

        private static string DescribeFoundationGap(IServiceProvider hostServices, IReadOnlyList<PluginInfo>? plugins)
        {
            if (plugins == null)
            {
                return LatestSwitchFailure(hostServices)
                    ?? MissingFoundationDirectory(hostServices)
                    ?? Say("插件还没有加载完成。");
            }

            var foundation = plugins.FirstOrDefault(p => IsFoundationPlugin(p.Id) || IsFoundationPlugin(p.Manifest.Id));
            if (foundation?.State == PluginState.Disabled)
                return Say("Core.Foundation 已停用。");
            if (!string.IsNullOrWhiteSpace(foundation?.ErrorMessage))
                return foundation.ErrorMessage;

            var missingDir = MissingFoundationDirectory(hostServices);
            if (missingDir != null) return missingDir;

            var others = string.Join("；", plugins
                .Where(p => p.State == PluginState.Failed && !string.IsNullOrWhiteSpace(p.ErrorMessage))
                .Take(3)
                .Select(p => $"{p.Id}：{p.ErrorMessage}"));
            if (others.Length > 0)
                return Say("当前加载的插件里没有 Core.Foundation。这些插件加载失败：{0}", others);

            return Say("当前加载的插件里没有正在运行的 Core.Foundation。");
        }

        private static string? LatestSwitchFailure(IServiceProvider hostServices)
        {
            var latest = hostServices.GetService<IShellSwitchLog>()?.Records.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(latest?.Error)) return null;
            return string.IsNullOrWhiteSpace(latest.Trigger)
                ? Say("插件还没有加载成功。最近一次失败：{0}", latest.Error)
                : Say("插件还没有加载成功。最近一次失败（{0}）：{1}", latest.Trigger, latest.Error);
        }

        private static string? MissingFoundationDirectory(IServiceProvider hostServices)
        {
            var root = hostServices.GetService<IPluginFileService>()?.PluginsDir;
            if (string.IsNullOrWhiteSpace(root)) return null;
            var dir = Path.Combine(root, "Core.Foundation");
            return Directory.Exists(dir) ? null : Say("plugins 下没有 Core.Foundation 目录（{0}）。", dir);
        }

        private static string Say(string template, params object?[] args)
            => args.Length == 0 ? UiText.T(template) : UiText.T(template, args);

        private static bool IsFoundationPlugin(string? id) =>
            string.Equals(id, "Core.Foundation", StringComparison.OrdinalIgnoreCase);
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    /// 将 Shell（插件）已注册的抽象契约转发到 Host DI，供 Blazor 组件 @inject 使用。
    /// 一律经 <see cref="ShellScopeHolder"/> 解析，避免请求 Ambient/Composite 回落 Host 导致递归或拿到已 Dispose 的请求级服务。
    /// </summary>
    public static class ShellServiceForwarding
    {
        public static IServiceCollection AddShellServiceForwarding(this IServiceCollection services)
        {
            services.TryAddScoped<ShellScopeHolder>();
            services.TryAddScoped<IShellServiceResolver, ShellServiceResolver>();
            return services;
        }

        /// <summary>
        /// 将插件实现的 <typeparamref name="TService"/> 桥接到 Host。
        /// Host 侧不要再注册同类型的真实实现，否则会与转发冲突。
        /// </summary>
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
            // 还没有第一代、也没有加载失败：和 ShellScopeHolder 一样报尚未就绪。
            // 有失败记录才带原因；非 Development 不把失败详情放进异常。
            if (!holder.TryGetServices(out var shellServices))
                throw new InvalidOperationException(NotReadyOrLoadGap<TService>(hostServices));
            // 解析时就确认当前代登记了它（缺插件时在注入处报清楚的错，而不是等第一次调用）；不创建、不缓存实例。
            if (shellServices.GetService<IServiceProviderIsService>()?.IsService(typeof(TService)) == false)
                throw new InvalidOperationException(DescribeMissingShellService<TService>(hostServices));
            // DispatchProxy 无法代理可回收程序集中的接口，直接从当前 Shell 解析
            if (typeof(TService).Assembly.IsCollectible)
                return ResolveFromShell<TService>(shellServices, hostServices);
            return ShellForwardingProxy<TService>.Create(holder, hostServices);
        }

        internal static TService? TryCreateProxy<TService>(ShellScopeHolder holder, IServiceProvider hostServices)
            where TService : class
        {
            if (!holder.TryGetServices(out var shellServices))
                return null;
            if (shellServices.GetService<IServiceProviderIsService>()?.IsService(typeof(TService)) == false)
                return null;
            if (typeof(TService).Assembly.IsCollectible)
                return shellServices.GetService<TService>();
            return ShellForwardingProxy<TService>.Create(holder, hostServices);
        }

        /// <summary>
        /// 将 Host 根容器中的单例实例桥进 Shell（同一引用，不因 Shell Dispose 而释放 Host 拥有物）。
        /// 插件命令在 Shell 里构造时依赖这些服务；漏桥会变成构造期 Optional→Required 失败。
        /// </summary>
        public static IServiceCollection BridgeHostSingleton<TService>(
            this IServiceCollection shellServices, IServiceProvider host)
            where TService : class
        {
            shellServices.AddSingleton(host.GetRequiredService<TService>());
            return shellServices;
        }

        /// <summary>
        /// 将 Host 请求作用域内的服务桥接到 Shell DI（如 Fluent <c>IDialogService</c>）。
        /// 插件命令处理器在 Shell 中解析时，可注入 Host Blazor UI 服务。
        /// </summary>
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

        /// <summary>
        /// 没有活动代时：加载没失败过就报尚未就绪。
        /// 失败过则交给 <see cref="DescribeMissingShellService{TService}"/>：开发环境的异常文字里带上那次原因，其它环境只记日志并返回统一句子。
        /// </summary>
        private static string NotReadyOrLoadGap<TService>(IServiceProvider hostServices)
        {
            var failed = hostServices.GetService<IShellSwitchLog>()?.Records.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(failed?.Error))
                return ShellScopeHolder.NotReadyMessage;
            return DescribeMissingShellService<TService>(hostServices);
        }

        /// <summary>
        /// 开发环境把真实原因放进异常文字，异常页才能看到。
        /// 其他环境只抛固定句子，原因写日志；页面走 /Error，接口走 <see cref="DefaultClientErrorMapper"/>。
        /// </summary>
        private static string DescribeMissingShellService<TService>(IServiceProvider hostServices)
        {
            var detail = DescribeShellGap<TService>(hostServices);
            var env = hostServices.GetService<IHostEnvironment>();
            if (env != null && !env.IsDevelopment())
            {
                hostServices.GetService<ILoggerFactory>()
                    ?.CreateLogger(typeof(ShellServiceForwarding))
                    .LogError("无法从 Shell 解析 {Service}。{Detail}", typeof(TService).FullName, detail);
                return DefaultClientErrorMapper.GenericMessage;
            }

            return detail;
        }

        private static string DescribeShellGap<TService>(IServiceProvider hostServices)
        {
            var plugins = hostServices.GetService<IShellHost>()?.ActiveShell?.LoadedPlugins;
            if (FoundationIsActive(plugins))
                return Say("Shell 未注册 {0}。Core.Foundation 已在运行，但没有登记这个服务。", typeof(TService).FullName);

            return Say("核心基础插件未加载（Core.Foundation），无法解析 {0}。{1}", typeof(TService).FullName, DescribeFoundationGap(hostServices, plugins));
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

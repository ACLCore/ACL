using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ACLPlugins.Runtime.Services;

namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// 一代 Shell：插件程序集、DI 容器、路由表、后台服务整体成组，构建完成后不再变化。
    /// 请求通过 <see cref="TryAcquireLease"/> 把自己钉在某一代上，容器与路由表因此必然同代；
    /// 退役走 <see cref="RetireAsync"/>：先拒绝新租约，等在途请求放手后只停后台服务；
    /// 容器与程序集留给还开着的 Blazor 页面会话用，真正释放只在 <see cref="Dispose"/>（宿主关闭）。
    /// </summary>
    public class ShellContext : IDisposable
    {
        private const int StateActive = 0;
        private const int StateRetiring = 1;
        private const int StateDisposed = 2;

        public int Generation { get; }
        public IServiceProvider ServiceProvider { get; }
        public ApplicationPartManager ApplicationPartManager { get; }

        /// <summary>本代 Shell 自己的路由表。路由条目里的 <see cref="ApiFunctionInfo.ServiceType"/> 与本容器同一 ALC。</summary>
        public IServiceRouter? Router { get; }

        // Keep references to loaded plugins for metadata
        public IReadOnlyList<PluginInfo> LoadedPlugins { get; }

        public IEnumerable<PluginInfo> ActivePlugins => LoadedPlugins.Where(p => p.State == PluginState.Active && p.IsEnabled);

        private readonly List<IHostedService> _hostedServices = [];
        private readonly ILogger _logger;
        private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _leases;
        private int _state = StateActive;

        public ShellContext(
            IServiceProvider serviceProvider,
            ApplicationPartManager applicationPartManager,
            IReadOnlyList<PluginInfo> loadedPlugins,
            IServiceRouter? router = null,
            int generation = 0,
            ILogger? logger = null)
        {
            ServiceProvider = serviceProvider;
            ApplicationPartManager = applicationPartManager;
            LoadedPlugins = loadedPlugins;
            Router = router;
            Generation = generation;
            _logger = logger ?? NullLogger.Instance;
        }

        public bool IsRetiring => Volatile.Read(ref _state) != StateActive;

        public int ActiveLeases => Volatile.Read(ref _leases);

        /// <summary>
        /// 为一次请求/一次事件派发取租约。退役中的 Shell 拒绝新租约，调用方应重读 ActiveShell。
        /// </summary>
        public bool TryAcquireLease(out ShellLease lease)
        {
            Interlocked.Increment(ref _leases);
            if (Volatile.Read(ref _state) != StateActive)
            {
                ReleaseLease();
                lease = null!;
                return false;
            }

            lease = new ShellLease(this);
            return true;
        }

        internal void ReleaseLease()
        {
            if (Interlocked.Decrement(ref _leases) == 0 && Volatile.Read(ref _state) != StateActive)
            {
                _drained.TrySetResult();
            }
        }

        /// <summary>
        /// Shell 只 BuildServiceProvider，不会走 IHost.Start。插件里 AddHostedService 必须在这里拉起。
        /// 单个后台服务起不来只记日志，不拖垮整代 Shell。
        /// </summary>
        public async Task StartHostedServicesAsync(CancellationToken cancellationToken = default)
        {
            foreach (var hosted in ServiceProvider.GetServices<IHostedService>())
            {
                try
                {
                    await hosted.StartAsync(cancellationToken);
                    _hostedServices.Add(hosted);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[插件第 {Generation} 次加载] 后台任务 {Type} 启动失败", Generation, hosted.GetType().FullName);
                }
            }
        }

        /// <summary>
        /// 退役本代 Shell：拒绝新租约、等待在途租约归零或超时后，仅停止本代后台服务。
        /// 容器与程序集不主动释放，避免仍存活的旧 Blazor 页面会话触发 ObjectDisposedException。
        /// </summary>
        /// <returns>true 表示在途请求全部放手；false 表示等到超时仍有请求在途。</returns>
        public async Task<bool> RetireAsync(TimeSpan drainTimeout, CancellationToken cancellationToken = default)
        {
            if (Interlocked.CompareExchange(ref _state, StateRetiring, StateActive) != StateActive)
            {
                return true;
            }

            if (Volatile.Read(ref _leases) == 0)
            {
                _drained.TrySetResult();
            }

            // 排空后立刻取消计时器：不然每退役一代就挂一个 30 秒的 Timer 等到期
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var finished = await Task.WhenAny(_drained.Task, Task.Delay(drainTimeout, timeout.Token));
            var drained = ReferenceEquals(finished, _drained.Task);
            timeout.Cancel();
            if (!drained)
            {
                _logger.LogWarning(
                    "[插件第 {Generation} 次加载] 等了 {Seconds} 秒还有 {Leases} 个请求没做完：后台任务照常停止，这些请求用这次加载的插件继续做完。",
                    Generation, drainTimeout.TotalSeconds, ActiveLeases);
            }

            StopHostedServices();
            return drained;
        }

        private void StopHostedServices()
        {
            foreach (var hosted in _hostedServices)
            {
                try
                {
                    hosted.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[插件第 {Generation} 次加载] 后台任务 {Type} 停止失败", Generation, hosted.GetType().FullName);
                }
            }
            _hostedServices.Clear();
        }

        /// <summary>
        /// 真正释放容器并卸载程序集。正常退役不会走到这里；只在宿主关闭等确定没人再用本代时调用。
        /// </summary>
        public void Dispose()
        {
            var previous = Interlocked.Exchange(ref _state, StateDisposed);
            if (previous == StateDisposed)
            {
                return;
            }
            _drained.TrySetResult();

            StopHostedServices();

            if (ServiceProvider is IDisposable disposableProvider)
            {
                try
                {
                    disposableProvider.Dispose();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[插件第 {Generation} 次加载] 释放插件服务失败", Generation);
                }
            }

            // Unload all collectible AssemblyLoadContexts
            foreach (var plugin in LoadedPlugins)
            {
                if (plugin.LoadContext != null && plugin.LoadContext.IsCollectible)
                {
                    try
                    {
                        plugin.LoadContext.Unload();
                    }
                    catch
                    {
                        // Ignore unload errors during GC
                    }
                }
            }
        }
    }

    /// <summary>
    /// 新工作要占的活动代。读到指针和取到租约之间旧代可能刚退役，所以最多重读一次。
    /// 租约非空才算占住。没有活动代，或两次都处在退役中，租约是空的，调用方不得开作用域。
    /// </summary>
    internal readonly struct ActiveGeneration
    {
        public ActiveGeneration(ShellContext? shell, ShellLease? lease)
        {
            Shell = shell;
            Lease = lease;
        }

        public ShellContext? Shell { get; }

        public ShellLease? Lease { get; }

        public static ActiveGeneration Take(IShellHost host)
        {
            ArgumentNullException.ThrowIfNull(host);
            var shell = host.ActiveShell;
            if (shell == null)
                return new ActiveGeneration(null, null);

            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (shell.TryAcquireLease(out var lease))
                    return new ActiveGeneration(shell, lease);

                shell = host.ActiveShell;
                if (shell == null)
                    return new ActiveGeneration(null, null);
            }

            return new ActiveGeneration(shell, null);
        }
    }

    /// <summary>
    /// 一次对某代 Shell 的占用凭证。Dispose 即归还。
    /// </summary>
    public sealed class ShellLease : IDisposable
    {
        private ShellContext? _shell;

        internal ShellLease(ShellContext shell)
        {
            _shell = shell;
        }

        public ShellContext Shell => _shell ?? throw new ObjectDisposedException(nameof(ShellLease));

        public void Dispose()
        {
            Interlocked.Exchange(ref _shell, null)?.ReleaseLease();
        }
    }

    public interface IShellHost
    {
        ShellContext ActiveShell { get; }
        Task ReloadShellContextAsync();

        /// <summary>带触发原因的重载，原因记入插件重载历史（插件管理页可见）。</summary>
        Task ReloadShellContextAsync(string reason) => ReloadShellContextAsync();

        /// <summary>
        /// 文件监听器用：磁盘上这组插件和当前一代一样就不重载，返回 false。
        /// 手动操作先写文件再重载，监听器随后那一次就是重复的。
        /// </summary>
        async Task<bool> ReloadIfPluginFilesChangedAsync(string reason)
        {
            await ReloadShellContextAsync(reason);
            return true;
        }
    }
}

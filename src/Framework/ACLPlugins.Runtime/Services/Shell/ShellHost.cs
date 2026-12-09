using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ACLPlugins.Abstractions;
using ACLPlugins.Runtime.Services;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;


namespace ACLPlugins.Runtime.Services.Shell
{
    /// <summary>
    /// Shell 代际切换：
    /// Build（构建本代容器与路由）→ Commit（更新全局目录、发布活动代）
    /// → Warm（预热、拉起后台服务）→ Retire（旧代排空请求、停止后台服务）。
    /// 同一时刻只允许一次切换在进行。
    /// </summary>
    public class ShellHost : IShellHost, IShellSwitchLog
    {
        private const int MaxSwitchRecords = 50;

        private ShellContext _activeShell = null!;
        private readonly IServiceProvider _rootProvider;
        private readonly ILogger<ShellHost> _logger;
        private readonly ShellBuilder _builder;
        private readonly SemaphoreSlim _switchGate = new(1, 1);
        private readonly TimeSpan _drainTimeout;
        private readonly List<ShellSwitchRecord> _records = new();
        private int _generation;
        private string _activeFingerprint = string.Empty;

        public ShellContext ActiveShell => Volatile.Read(ref _activeShell);

        public IReadOnlyList<ShellSwitchRecord> Records
        {
            get { lock (_records) return _records.ToList(); }
        }

        public ShellHost(
            IServiceProvider rootProvider, 
            ILogger<ShellHost> logger,
            IPluginAssemblyLoader assemblyLoader,
            IConfiguration configuration,
            IPluginFileService? pluginFiles = null,
            Microsoft.AspNetCore.Hosting.IWebHostEnvironment? env = null)
        {
            _rootProvider = rootProvider;
            _logger = logger;
            var pluginsDirectory = pluginFiles?.PluginsDir
                ?? PluginPaths.FromConfiguration(configuration, env?.ContentRootPath);
            _builder = new ShellBuilder(rootProvider, assemblyLoader, configuration, pluginsDirectory, logger);
            var seconds = rootProvider.GetService<ACLPlugins.Runtime.Options.AclRuntimeOptions>()?.ShellDrainTimeoutSeconds ?? 30;
            _drainTimeout = TimeSpan.FromSeconds(Math.Max(0, seconds));
        }

        public Task ReloadShellContextAsync() => SwitchGenerationAsync("手动重载", onlyIfFilesChanged: false);

        public Task ReloadShellContextAsync(string reason) => SwitchGenerationAsync(reason, onlyIfFilesChanged: false);

        public Task<bool> ReloadIfPluginFilesChangedAsync(string reason) => SwitchGenerationAsync(reason, onlyIfFilesChanged: true);

        public Task InitializeAsync() => SwitchGenerationAsync("启动", onlyIfFilesChanged: false);

        /// <returns>是否真的切了一代。</returns>
        private async Task<bool> SwitchGenerationAsync(string trigger, bool onlyIfFilesChanged)
        {
            await _switchGate.WaitAsync();
            try
            {
                // 建表、种子、目录同步、拉起后台服务都是系统代码：显式全量穿透行范围。
                // AsyncLocal 会带进这里启动的后台任务；async 方法返回后调用方的状态不受影响。
                using var loadAll = ACLPlugins.Security.DataAuthContext.LoadAll("宿主启动：建表、种子、目录同步、拉起后台服务都是系统代码");

                var oldShell = ActiveShell;

                // 上传 / 回滚先写文件再手动重载，文件监听器一秒后又会来一次：
                // 磁盘上这组 DLL 和当前这代一样，就不再白建一遍。
                var fingerprint = _builder.ComputePluginFingerprint();
                if (onlyIfFilesChanged && oldShell != null && string.Equals(fingerprint, _activeFingerprint, StringComparison.Ordinal))
                {
                    _logger.LogInformation("[插件第 {Generation} 次加载] 插件文件没有变化，不重新加载（原因：{Trigger}）", oldShell.Generation, trigger);
                    return false;
                }

                // 每次尝试都占一个代号，构建失败也不回退：失败记录和下一次成功的记录不会共用同一个 #N。
                var generation = ++_generation;
                var record = new ShellSwitchRecord
                {
                    Generation = generation,
                    PreviousGeneration = oldShell?.Generation,
                    Trigger = string.IsNullOrWhiteSpace(trigger) ? "手动重载" : trigger,
                    StartedAt = DateTime.Now
                };
                _logger.LogInformation("[插件第 {Generation} 次加载] 开始（原因：{Trigger}）", generation, record.Trigger);

                using var entityRegistrations=ACLPlugins.Data.EntityRegistry.BeginRegistration();
                ShellContext newShell;
                try
                {
                    newShell = await _builder.BuildAsync(generation, isFirstShell: oldShell == null);
                }
                catch (Exception ex)
                {
                    record.Error = ex.Message;
                    AddRecord(record);
                    _logger.LogError(ex, "[插件第 {Generation} 次加载] 失败，继续使用第 {Previous} 次加载的插件", generation, oldShell?.Generation);
                    _rootProvider.GetService<PluginManager>()?.TriggerPluginsChanged();
                    throw;
                }

                record.Changes = PluginChangeDiff.Compute(oldShell?.LoadedPlugins, newShell.LoadedPlugins);

                entityRegistrations.Commit();
                entityRegistrations.Dispose();
                Commit(newShell);
                _activeFingerprint = fingerprint;
                record.ActivatedAt = DateTime.Now;
                AddRecord(record);
                LogChanges(record);

                try
                {
                    await WarmAsync(newShell);
                }
                finally
                {
                    // 新代已经提交，预热失败也必须停止旧代后台服务。
                    if (oldShell != null)
                        _ = RetireAsync(oldShell);
                }

                _rootProvider.GetService<PluginManager>()?.TriggerPluginsChanged();
                return true;
            }
            finally
            {
                _switchGate.Release();
            }
        }

        private void AddRecord(ShellSwitchRecord record)
        {
            lock (_records)
            {
                _records.Insert(0, record);
                if (_records.Count > MaxSwitchRecords)
                {
                    _records.RemoveRange(MaxSwitchRecords, _records.Count - MaxSwitchRecords);
                }
            }
        }

        private ShellSwitchRecord? FindRecord(int generation)
        {
            lock (_records) return _records.FirstOrDefault(r => r.Generation == generation && r.Error == null);
        }

        private void LogChanges(ShellSwitchRecord record)
        {
            _logger.LogInformation(
                "[插件第 {Generation} 次加载] 已生效{Replaced}，耗时 {Elapsed:F1}s：新增 {Added}，更新 {Updated}，移除 {Removed}，失败 {Failed}",
                record.Generation,
                record.PreviousGeneration is { } previous ? $"，替换第 {previous} 次加载" : string.Empty,
                record.BuildDuration?.TotalSeconds ?? 0,
                record.AddedCount, record.UpdatedCount, record.RemovedCount, record.FailedCount);

            foreach (var change in record.Changes.Where(c => c.Kind != PluginChangeKind.Unchanged))
            {
                _logger.LogInformation(
                    "[插件第 {Generation} 次加载]   {Kind} {Name}: {OldVersion} ({OldHash}) → {NewVersion} ({NewHash}){Error}",
                    record.Generation, change.Kind, change.Name,
                    change.OldVersion ?? "-", change.ShortOldHash,
                    change.NewVersion ?? "-", change.ShortNewHash,
                    string.IsNullOrEmpty(change.Error) ? string.Empty : " 错误：" + change.Error);
            }
        }

        /// <summary>
        /// 进程级静态目录与 ActiveShell 指针在这里一次切完，中间没有 await：
        /// 全局目录逐项更新后发布 ActiveShell；请求的容器与路由由 Shell 租约固定。
        /// </summary>
        private void Commit(ShellContext newShell)
        {
            // 为实体模型注入校验元数据提供者（与 UI 注册表解耦，实体只依赖 IEntityRuleMetadataProvider 抽象）
            ACLPlugins.Core.Framework.EntityRuntime.RuleMetadata =
                new ACLPlugins.UI.Definition.GridLayoutRuleMetadataProvider(
                    newShell.ServiceProvider.GetRequiredService<ACLPlugins.UI.Definition.IGridLayoutRegistry>());

            // 目录只认本代 Shell 的插件 ALC，避免 Unload 中的旧版与新版并存。
            ACLPlugins.Abstractions.Reflection.PluginAssemblyCatalog.ReplaceActiveContexts(
                newShell.LoadedPlugins
                    .Where(p => p.State == PluginState.Active && p.LoadContext != null)
                    .Select(p => (System.Runtime.Loader.AssemblyLoadContext)p.LoadContext!));

            if (_rootProvider.GetService<ACLPlugins.Core.Localization.PoCatalogRegistry>() is { } poRegistry)
            {
                poRegistry.ClearPlugins();
                var hostEnv = _rootProvider.GetService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>();
                poRegistry.DiscoverLoadedAssemblies(hostEnv?.ContentRootPath);
                foreach (var plugin in newShell.LoadedPlugins.Where(p => p.State == PluginState.Active))
                {
                    if (string.IsNullOrWhiteSpace(plugin.AssemblyPath)) continue;
                    var pluginDir = Path.GetDirectoryName(plugin.AssemblyPath);
                    if (string.IsNullOrWhiteSpace(pluginDir)) continue;
                    var locDir = Path.Combine(pluginDir, "Localization");
                    if (Directory.Exists(locDir))
                    {
                        var asmName = plugin.PluginAssembly?.GetName().Name ?? plugin.Id;
                        poRegistry.RegisterPlugin(plugin.Id, asmName, locDir);
                    }
                }
            }

            ACLPlugins.UI.Definition.ClientMetaModel.PageViewLocator.ClearCache();
            ACLPlugins.Data.Operations.Services.PageViewResolver.ClearCache();
            ACLPlugins.Core.PageConfig.PageConfigRegistry.BeginGeneration();
            // 命令处理器不另做缓存，调度时读当前 Shell 的 ICommandHandlerDescriptor。
            ACLPlugins.UI.Definition.ClientMetaModel.PageViewLocator.ServiceProviderAccessor =
                () => ACLPlugins.Abstractions.AppServices.Current;

            // MVC 控制器程序集：换成本代插件
            var rootPartManager = newShell.ApplicationPartManager;
            var partsToRemove = rootPartManager.ApplicationParts.Where(p =>
                p != null && !string.IsNullOrEmpty(p.Name) && p.Name.StartsWith("ACLPlugins.") && p.Name != "ACLPlugins.Runtime" && p.Name != "ACLPlugins.Core"
            ).ToList();
            foreach (var part in partsToRemove) rootPartManager.ApplicationParts.Remove(part);
            foreach (var plugin in newShell.LoadedPlugins)
            {
                if (plugin.PluginAssembly != null && plugin.State == PluginState.Active)
                {
                    rootPartManager.ApplicationParts.Add(new AssemblyPart(plugin.PluginAssembly));
                }
            }
            _rootProvider.GetService<MyActionDescriptorChangeProvider>()?.HasChanged();

            // Blazor 组件路由表和 MVC 控制器一样，按当前这代插件重建：
            // 热加载进来的插件页面才匹配得到路由，卸掉的页面不再可访问。
            _rootProvider.GetService<RazorComponentEndpointRefresher>()?.Refresh(
                newShell.LoadedPlugins
                    .Where(p => p.State == PluginState.Active && p.PluginAssembly != null)
                    .Select(p => p.PluginAssembly!),
                _logger);

            Volatile.Write(ref _activeShell, newShell);
        }

        /// <summary>
        /// 新代已经在服务：这里只是把缓存填满、拉起后台服务。
        /// 没预热到的页面由请求按需构建，结果一样。
        /// </summary>
        private async Task WarmAsync(ShellContext shell)
        {
            // ALC 与 ServiceProviderAccessor 就绪后，预热全系统 PageView
            try
            {
                ACLPlugins.UI.Definition.ClientMetaModel.PageViewLocator.WarmAll();
            }
            finally
            {
                ACLPlugins.Core.PageConfig.PageConfigRegistry.CompleteGeneration();
            }

            await shell.StartHostedServicesAsync();
            _logger.LogInformation("[插件第 {Generation} 次加载] 已启动 {Count} 个后台任务",
                shell.Generation, shell.ServiceProvider.GetServices<Microsoft.Extensions.Hosting.IHostedService>().Count());
        }

        private async Task RetireAsync(ShellContext oldShell)
        {
            var record = FindRecord(oldShell.Generation);
            try
            {
                var inflight = oldShell.ActiveLeases;
                if (record != null)
                {
                    record.RetireStartedAt = DateTime.Now;
                    record.InflightAtRetire = inflight;
                }
                _logger.LogInformation("[插件第 {Generation} 次加载] 停止接收新请求，还有 {Leases} 个请求在处理", oldShell.Generation, inflight);

                var drained = await oldShell.RetireAsync(_drainTimeout);

                if (record != null)
                {
                    record.RetiredAt = DateTime.Now;
                    record.RetireTimedOut = !drained;
                }
                _logger.LogInformation("[插件第 {Generation} 次加载] 已下线，后台任务已停止{Note}", oldShell.Generation,
                    drained ? string.Empty : "（有请求超过等待时间，让它们用这次加载的插件继续做完）");
            }
            catch (Exception ex)
            {
                if (record != null)
                {
                    record.RetiredAt = DateTime.Now;
                    record.Error = "下线失败：" + ex.Message;
                }
                _logger.LogError(ex, "[插件第 {Generation} 次加载] 下线失败", oldShell.Generation);
            }
            finally
            {
                _rootProvider.GetService<PluginManager>()?.TriggerPluginsChanged();
            }
        }

    }
}

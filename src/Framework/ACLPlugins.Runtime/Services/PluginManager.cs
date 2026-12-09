using ACLPlugins.Core;
using ACLPlugins.Abstractions;
using ACLPlugins.Abstractions.Routing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using ACLPlugins.Runtime.Services.Shell;

namespace ACLPlugins.Runtime.Services
{
    public class PluginManager
    {
        private readonly IShellHost _shellHost;
        private readonly IPluginFileService _fileService;
        private readonly IActionDescriptorCollectionProvider? _actionDescriptorProvider;
        private readonly IShellSwitchLog? _switchLog;

        public event Action? OnPluginsChanged;

        public PluginManager(
            IShellHost shellHost,
            IPluginFileService fileService,
            IActionDescriptorCollectionProvider? actionDescriptorProvider = null,
            IShellSwitchLog? switchLog = null)
        {
            _shellHost = shellHost;
            _fileService = fileService;
            _actionDescriptorProvider = actionDescriptorProvider;
            _switchLog = switchLog ?? shellHost as IShellSwitchLog;
        }

        /// <summary>当前活动 Shell 的代号；尚未启动时为 0。</summary>
        public int CurrentGeneration => _shellHost.ActiveShell?.Generation ?? 0;

        /// <summary>插件重载记录，最新在前。</summary>
        public IReadOnlyList<ShellSwitchRecord> GetSwitchHistory()
            => _switchLog?.Records ?? Array.Empty<ShellSwitchRecord>();

        public IEnumerable<PluginInfo> GetActivePlugins()
        {
            return _shellHost.ActiveShell?.ActivePlugins ?? Enumerable.Empty<PluginInfo>();
        }
        
        public IEnumerable<PluginInfo> GetAllPlugins()
        {
            return _shellHost.ActiveShell?.LoadedPlugins.OrderByDescending(p => p.LoadedAt) ?? Enumerable.Empty<PluginInfo>();
        }

        /// <summary>
        /// 直接从 ASP.NET Core 原生已构建的 Action 描述符和 ACL 路由表中获取插件的所有 API 端点
        /// </summary>
        public List<PluginApiEndpoint> GetPluginEndpoints(PluginInfo plugin)
        {
            var list = new List<PluginApiEndpoint>();
            if (plugin?.PluginAssembly == null) return list;

            // 1. 直接读取 ASP.NET Core 原生已构建的 ActionDescriptors
            var actionDescriptors = _actionDescriptorProvider?.ActionDescriptors?.Items;
            if (actionDescriptors != null)
            {
                foreach (var ad in actionDescriptors.OfType<ControllerActionDescriptor>())
                {
                    if (ad.ControllerTypeInfo.Assembly == plugin.PluginAssembly)
                    {
                        var httpConstraint = ad.ActionConstraints?.OfType<Microsoft.AspNetCore.Mvc.ActionConstraints.HttpMethodActionConstraint>().FirstOrDefault();
                        var httpMethod = httpConstraint?.HttpMethods.FirstOrDefault() ?? "GET/POST";
                        var route = ad.AttributeRouteInfo?.Template ?? $"api/{ad.ControllerName}/{ad.ActionName}";
                        list.Add(new PluginApiEndpoint
                        {
                            HttpMethod = httpMethod.ToUpperInvariant(),
                            Route = route.StartsWith("/") ? route : "/" + route,
                            ActionName = ad.ActionName,
                            ControllerOrService = ad.ControllerName,
                            Description = $"{ad.ControllerName}.{ad.ActionName}"
                        });
                    }
                }
            }

            // 2. 读当前这代 Shell 自己的路由表
            var router = _shellHost.ActiveShell?.Router;
            if (router != null)
            {
                var routes = router.GetAllRoutes().Where(r => r.PluginId == plugin.Id || (plugin.PluginAssembly != null && r.ServiceType?.Assembly == plugin.PluginAssembly));
                foreach (var r in routes)
                {
                    list.Add(new PluginApiEndpoint
                    {
                        HttpMethod = r.HttpMethod,
                        Route = r.FullPath,
                        ActionName = r.MethodName,
                        ControllerOrService = r.ServiceName,
                        Description = r.Description
                    });
                }
            }

            return list;
        }

        public void TriggerPluginsChanged()
        {
            OnPluginsChanged?.Invoke();
        }

        public Task ReloadAsync() => ReloadAsync("手动重载");

        public async Task ReloadAsync(string reason)
        {
            await _shellHost.ReloadShellContextAsync(reason);
            TriggerPluginsChanged();
        }

        /// <summary>
        /// 不能停用的插件：自己是核心，或者有核心插件（直接或间接）依赖它。
        /// 返回 null 表示可以操作；否则返回原因。
        /// </summary>
        public string? GetProtectionReason(PluginInfo plugin)
        {
            if (plugin.IsCore) return $"{plugin.Manifest.Name} 是核心插件";

            var all = GetAllPlugins().ToList();
            var dependents = new List<string>();
            foreach (var core in all.Where(p => p.IsCore && p.State != PluginState.Disabled))
            {
                if (DependsOn(core, plugin, all, new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
                    dependents.Add(core.Manifest.Name);
            }

            return dependents.Count == 0
                ? null
                : $"核心插件 {string.Join("、", dependents)} 依赖 {plugin.Manifest.Name}";
        }

        public bool IsProtected(PluginInfo plugin) => GetProtectionReason(plugin) != null;

        private static bool DependsOn(PluginInfo from, PluginInfo target, List<PluginInfo> all, HashSet<string> visited)
        {
            if (!visited.Add(from.Id)) return false;
            foreach (var dep in from.Manifest.Dependencies ?? Array.Empty<string>())
            {
                if (Matches(target, dep)) return true;
                var next = all.FirstOrDefault(p => Matches(p, dep));
                if (next != null && DependsOn(next, target, all, visited)) return true;
            }
            return false;
        }

        private static bool Matches(PluginInfo plugin, string dependency)
        {
            var dep = dependency.Trim();
            var depShort = dep.StartsWith("ACLPlugins.", StringComparison.OrdinalIgnoreCase) ? dep["ACLPlugins.".Length..] : dep;
            var assemblyName = plugin.PluginAssembly?.GetName().Name
                ?? (string.IsNullOrEmpty(plugin.AssemblyPath) ? null : Path.GetFileNameWithoutExtension(plugin.AssemblyPath));
            var assemblyShort = assemblyName != null && assemblyName.StartsWith("ACLPlugins.", StringComparison.OrdinalIgnoreCase)
                ? assemblyName["ACLPlugins.".Length..]
                : assemblyName;

            return Eq(plugin.Id, dep) || Eq(plugin.Id, depShort)
                || Eq(plugin.Manifest.Id, dep) || Eq(plugin.Manifest.Id, depShort)
                || Eq(plugin.Manifest.Name, dep)
                || Eq(assemblyName, dep) || Eq(assemblyShort, depShort);

            static bool Eq(string? a, string? b) => !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private void EnsureNotCore(PluginInfo plugin, string action)
        {
            // 给用户的原因只从固定几句里取，不带插件内部名称（dr eggbot 裁定 #102）
            if (plugin.IsCore)
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"该插件是核心插件，不能{action}。");
            if (IsProtected(plugin))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException($"该插件被其他核心插件依赖，不能{action}。");
        }

        /// <summary>
        /// 把插件目录当前这一版快照进 plugins/.history/{目录}_{版本}_{hash8}，返回快照路径；目录里没有插件时返回 null。
        /// 替换、回滚之前都先调它：旧文件留着，才有东西可以回滚；快照名里的 hash 和插件日志里的一致。
        /// 同一版本重复归档会覆盖同名快照，不会堆积。
        /// </summary>
        public string? ArchiveCurrentVersion(string folderName)
        {
            if (string.IsNullOrWhiteSpace(folderName)) return null;
            var current = GetAllPlugins().FirstOrDefault(p =>
                !string.IsNullOrEmpty(p.AssemblyPath)
                && string.Equals(Path.GetFileName(Path.GetDirectoryName(p.AssemblyPath)), folderName, StringComparison.OrdinalIgnoreCase));
            if (current == null || !File.Exists(current.AssemblyPath)) return null;

            var version = string.IsNullOrEmpty(current.DisplayVersion) ? "0" : current.DisplayVersion;
            var hash = string.IsNullOrEmpty(current.ShortHash) ? "nohash" : current.ShortHash;
            var archived = _fileService.ArchivePluginToHistory(current.AssemblyPath, folderName, version, hash);
            return string.Equals(archived, current.AssemblyPath, StringComparison.OrdinalIgnoreCase) ? null : archived;
        }

        public async Task RollbackPluginAsync(string pluginName, string historyDirName)
        {
            var history = _fileService.GetPluginHistory(pluginName);
            var target = history.FirstOrDefault(h => Path.GetFileName(h.DirectoryPath).Equals(historyDirName, StringComparison.OrdinalIgnoreCase));
            if (target != null)
            {
                var targetDir = Path.Combine(_fileService.PluginsDir, pluginName);
                if (Directory.Exists(target.DirectoryPath))
                {
                    // 当前这版先进历史，回滚之后还能滚回来
                    ArchiveCurrentVersion(pluginName);
                    ReplaceDirectory(target.DirectoryPath, targetDir);
                }
                await ReloadAsync($"回滚 {pluginName} → {historyDirName}");
            }
        }

        /// <summary>
        /// 用 <paramref name="sourceDir"/> 的内容整体替换 <paramref name="targetDir"/>：
        /// 先把快照复制到同级的 <c>.temp_rollback_*</c>，再把现有目录挪到 <c>.temp_old_*</c>，最后把新目录挪到位。
        /// 中途任何一步失败都把现有目录挪回来——回滚不成功时插件目录保持原样，不会只剩一个空目录让下一代加载失败。
        /// <c>.temp_</c> 前缀的目录文件监听器和指纹都不认，中间状态不会触发重载。
        /// </summary>
        internal static void ReplaceDirectory(string sourceDir, string targetDir)
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(targetDir))
                ?? throw new InvalidOperationException($"插件目录 {targetDir} 没有上级目录。");
            var token = Guid.NewGuid().ToString("N")[..8];
            var staging = Path.Combine(parent, $".temp_rollback_{token}");
            var backup = Path.Combine(parent, $".temp_old_{token}");

            CopyDirectory(sourceDir, staging);

            var hadTarget = Directory.Exists(targetDir);
            try
            {
                if (hadTarget) Directory.Move(targetDir, backup);
                Directory.Move(staging, targetDir);
            }
            catch
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
                if (hadTarget && !Directory.Exists(targetDir) && Directory.Exists(backup))
                {
                    Directory.Move(backup, targetDir);
                }
                throw;
            }

            // 旧目录里可能还有正在被静态文件中间件读的文件；删不掉就留在 .temp_old_ 下，不影响加载
            try { if (Directory.Exists(backup)) Directory.Delete(backup, true); } catch { }
        }

        private static void CopyDirectory(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);
            foreach (var file in Directory.GetFiles(sourceDir, "*.*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(sourceDir, file);
                var dest = Path.Combine(destDir, rel);
                var destFolder = Path.GetDirectoryName(dest);
                if (destFolder != null && !Directory.Exists(destFolder)) Directory.CreateDirectory(destFolder);
                File.Copy(file, dest, true);
            }
        }

        public void RollbackPlugin(string pluginName, string historyDir)
        {
            _ = RollbackPluginAsync(pluginName, historyDir);
        }

        /// <summary>
        /// 停用 / 启用插件。状态写进 plugins/.state.json，重启后仍然生效；
        /// 然后整体重载一次：停用的插件这一代不加载，它的服务、路由、后台任务、菜单全部消失。
        /// </summary>
        public async Task SetEnabledAsync(string pluginId, bool enabled)
        {
            var plugin = GetAllPlugins().FirstOrDefault(p => p.Id == pluginId);
            if (plugin == null || string.IsNullOrEmpty(plugin.AssemblyPath)) return;
            if (!enabled) EnsureNotCore(plugin, "停用");

            var folder = Path.GetFileName(Path.GetDirectoryName(plugin.AssemblyPath) ?? string.Empty);
            if (string.IsNullOrEmpty(folder)) return;

            PluginStateFile.SetDisabled(_fileService.PluginsDir, folder, disabled: !enabled);
            await ReloadAsync(enabled ? $"启用 {plugin.Manifest.Name}" : $"停用 {plugin.Manifest.Name}");
        }

        public Task ToggleEnableAsync(string pluginId)
        {
            var plugin = GetAllPlugins().FirstOrDefault(p => p.Id == pluginId);
            return plugin == null ? Task.CompletedTask : SetEnabledAsync(pluginId, !plugin.IsEnabled);
        }
    }
}

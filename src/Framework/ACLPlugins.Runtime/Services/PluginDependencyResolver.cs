using System;
using System.Collections.Generic;
using System.Linq;

namespace ACLPlugins.Runtime.Services
{
    /// <summary>
    /// 插件依赖解析与拓扑排序器。
    /// 负责在装载阶段校验插件依赖完整性、缺失依赖熔断保护、以及确定性拓扑初始化保序。
    /// </summary>
    public static class PluginDependencyResolver
    {
        public static List<PluginInfo> ResolveAndSort(List<PluginInfo> plugins)
        {
            if (plugins == null || plugins.Count == 0) return new List<PluginInfo>();

            // 1. 构建可用插件标识集合。停用的插件不算可用：依赖它的插件要明确报「前置依赖已停用」。
            var availableNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var disabledNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in plugins)
            {
                var target = p.State == PluginState.Disabled ? disabledNames : availableNames;
                AddNames(target, p);
            }

            // 2. 校验前置依赖
            foreach (var p in plugins)
            {
                if (p.State == PluginState.Disabled) continue;
                if (p.Manifest.Dependencies != null && p.Manifest.Dependencies.Length > 0)
                {
                    var missing = new List<string>();
                    var disabled = new List<string>();
                    foreach (var dep in p.Manifest.Dependencies)
                    {
                        var depClean = dep.Trim();
                        if (depClean.StartsWith("ACLPlugins.")) depClean = depClean.Substring("ACLPlugins.".Length);

                        if (availableNames.Contains(dep) || availableNames.Contains(depClean)) continue;
                        if (disabledNames.Contains(dep) || disabledNames.Contains(depClean))
                            disabled.Add(dep);
                        else
                            missing.Add(dep);
                    }

                    if (missing.Count > 0 || disabled.Count > 0)
                    {
                        p.State = PluginState.Failed;
                        var parts = new List<string>();
                        if (disabled.Count > 0) parts.Add($"前置依赖已停用: {string.Join(", ", disabled)}");
                        if (missing.Count > 0) parts.Add($"缺少前置依赖: {string.Join(", ", missing)}");
                        p.ErrorMessage = string.Join("；", parts);
                    }
                }
            }

            // 3. 有向无环图 (DAG) 拓扑排序
            var validPlugins = plugins.Where(p => p.State == PluginState.Active).ToList();
            var failedPlugins = plugins.Where(p => p.State != PluginState.Active).ToList();

            var sorted = TopologicalSort(validPlugins);
            sorted.AddRange(failedPlugins);
            return sorted;
        }

        private static void AddNames(HashSet<string> target, PluginInfo p)
        {
            if (!string.IsNullOrEmpty(p.Id)) target.Add(p.Id);
            if (!string.IsNullOrEmpty(p.Manifest.Id)) target.Add(p.Manifest.Id);
            if (!string.IsNullOrEmpty(p.Manifest.Name)) target.Add(p.Manifest.Name);

            // 停用的插件没有加载程序集，用文件名代替
            var assemblyName = p.PluginAssembly?.GetName().Name
                ?? (string.IsNullOrEmpty(p.AssemblyPath) ? null : System.IO.Path.GetFileNameWithoutExtension(p.AssemblyPath));
            if (!string.IsNullOrEmpty(assemblyName)) target.Add(assemblyName);

            // 支持去除 ACLPlugins. 前缀的简写匹配
            foreach (var name in target.ToList())
            {
                if (name.StartsWith("ACLPlugins.", StringComparison.OrdinalIgnoreCase))
                    target.Add(name.Substring("ACLPlugins.".Length));
            }
        }

        private static List<PluginInfo> TopologicalSort(List<PluginInfo> plugins)
        {
            var result = new List<PluginInfo>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var dict = new Dictionary<string, PluginInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in plugins)
            {
                if (!string.IsNullOrEmpty(p.Manifest.Id)) dict[p.Manifest.Id] = p;
                if (!string.IsNullOrEmpty(p.Manifest.Name)) dict[p.Manifest.Name] = p;
                if (p.PluginAssembly != null) dict[p.PluginAssembly.GetName().Name ?? ""] = p;
                if (!string.IsNullOrEmpty(p.Id)) dict[p.Id] = p;
            }

            void Visit(PluginInfo plugin)
            {
                var key = plugin.Id;
                if (visited.Contains(key)) return;
                if (visiting.Contains(key))
                {
                    // 检测到循环依赖，安全跳出，降级为默认顺序
                    return;
                }

                visiting.Add(key);

                if (plugin.Manifest.Dependencies != null)
                {
                    foreach (var dep in plugin.Manifest.Dependencies)
                    {
                        if (dict.TryGetValue(dep, out var depPlugin) || 
                            dict.TryGetValue("ACLPlugins." + dep, out depPlugin))
                        {
                            Visit(depPlugin);
                        }
                    }
                }

                visiting.Remove(key);
                visited.Add(key);
                result.Add(plugin);
            }

            foreach (var p in plugins.OrderBy(p => p.Manifest.Order))
            {
                Visit(p);
            }

            return result;
        }
    }
}

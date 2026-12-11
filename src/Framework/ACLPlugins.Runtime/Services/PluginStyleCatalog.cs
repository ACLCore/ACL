using System.Collections.Generic;
using System.IO;
using ACLPlugins.Abstractions;
using ACLPlugins.Runtime.Extensions;

namespace ACLPlugins.Runtime.Services;

/// <summary>
/// 收集已启用插件需要注入宿主首屏的样式表链接，跳过内部目录与已停用插件，避免样式污染和多余请求。
/// </summary>
public static class PluginStyleCatalog
{
    public static List<string> DiscoverHrefs(string pluginsRoot)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(pluginsRoot) || !Directory.Exists(pluginsRoot))
            return result;

        var disabled = PluginStateFile.LoadDisabled(pluginsRoot);

        foreach (var pluginDir in Directory.GetDirectories(pluginsRoot))
        {
            var folderName = Path.GetFileName(pluginDir);
            if (PluginPaths.IsInternalDirectory(folderName) || disabled.Contains(folderName))
                continue;

            var wwwroot = Path.Combine(pluginDir, "wwwroot");
            if (!Directory.Exists(wwwroot))
                continue;

            var assemblyName = PluginStaticFilesExtensions.ResolveContentAssemblyName(pluginDir);
            if (string.IsNullOrEmpty(assemblyName))
                continue;

            foreach (var css in Directory.GetFiles(wwwroot, "*.styles.css"))
            {
                var v = File.GetLastWriteTimeUtc(css).Ticks;
                result.Add($"/_content/{assemblyName}/{Path.GetFileName(css)}?v={v}");
            }

            var cssDir = Path.Combine(wwwroot, "css");
            if (Directory.Exists(cssDir))
            {
                foreach (var css in Directory.GetFiles(cssDir, "*.css"))
                {
                    var v = File.GetLastWriteTimeUtc(css).Ticks;
                    result.Add($"/_content/{assemblyName}/css/{Path.GetFileName(css)}?v={v}");
                }
            }
        }

        return result;
    }
}

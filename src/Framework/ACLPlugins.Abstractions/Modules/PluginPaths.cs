using Microsoft.Extensions.Configuration;

namespace ACLPlugins.Abstractions;

/// <summary>
/// Host 插件目录：默认 ContentRoot/plugins。可通过配置 <c>AclRuntime:PluginsPath</c> 覆盖（相对或绝对路径）。
/// </summary>
public static class PluginPaths
{
    public const string DefaultFolderName = "plugins";
    public const string ConfigKey = "AclRuntime:PluginsPath";

    /// <summary>插件目录中的历史快照和临时目录，不参与加载与监听。</summary>
    public static bool IsInternalDirectory(string name) =>
        name.StartsWith(".history", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith(".temp_", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith(".trash", StringComparison.OrdinalIgnoreCase);

    public static string Resolve(string? contentRoot, string? pluginsPath = null)
    {
        var root = string.IsNullOrWhiteSpace(contentRoot) ? AppContext.BaseDirectory : contentRoot;
        var path = string.IsNullOrWhiteSpace(pluginsPath) ? DefaultFolderName : pluginsPath.Trim();
        return Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path));
    }

    public static string FromConfiguration(IConfiguration? configuration, string? contentRoot)
        => Resolve(contentRoot, configuration?[ConfigKey]);
}

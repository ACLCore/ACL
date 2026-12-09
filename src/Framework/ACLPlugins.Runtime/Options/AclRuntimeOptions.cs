namespace ACLPlugins.Runtime.Options
{
    public class AclRuntimeOptions
    {
        /// <summary>
        /// 插件目录，相对 ContentRoot 或绝对路径。默认 <see cref="ACLPlugins.Abstractions.PluginPaths.DefaultFolderName"/>。
        /// 也可由配置 <c>AclRuntime:PluginsPath</c> / 环境变量 <c>AclRuntime__PluginsPath</c> 覆盖。
        /// </summary>
        public string PluginsPath { get; set; } = ACLPlugins.Abstractions.PluginPaths.DefaultFolderName;

        /// <summary>
        /// 是否启用插件目录热变动监听，默认 true
        /// </summary>
        public bool EnableWatcher { get; set; } = true;

        /// <summary>
        /// 慢请求预警耗时阈值（毫秒），默认 3000ms（3秒）
        /// 超过此阈值的 HTTP API 请求将自动触发 [Slow Request Warning] 告警日志
        /// </summary>
        public long SlowRequestThresholdMs { get; set; } = 3000;

        /// <summary>
        /// 插件热重载后，旧一代 Shell 等在途请求放手的最长秒数，默认 30 秒。
        /// 到点不再等，直接停旧代后台服务；容器与程序集保留给旧的 Blazor 页面会话，不会被释放。
        /// </summary>
        public int ShellDrainTimeoutSeconds { get; set; } = 30;

        public string ResolvePluginsDirectory(string? contentRoot)
            => ACLPlugins.Abstractions.PluginPaths.Resolve(contentRoot, PluginsPath);
    }
}

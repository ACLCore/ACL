using System;
using System.Reflection;
using System.Runtime.Loader;

namespace ACLPlugins.Runtime.Services
{
    /// <summary>
    /// 可回收插件隔离加载上下文：仅解析本插件目录依赖，宿主共享程序集（含 Notifications/Workflows 契约）交由 Default ALC 加载以保持类型一致。
    /// </summary>
    public class CollectibleAssemblyLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;
        private readonly string _pluginDirectory;

        public CollectibleAssemblyLoadContext(string pluginPath) : base(isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginPath);
            _pluginDirectory = Path.GetDirectoryName(Path.GetFullPath(pluginPath))!;
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (IsHostSharedAssembly(assemblyName.Name))
            {
                // 返回 null → 由 AssemblyLoadContext.Default 加载，保证类型身份一致
                return null;
            }

            string? assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
            if (assemblyPath != null && File.Exists(assemblyPath))
            {
                return LoadDependency(assemblyPath);
            }

            var localPath = Path.Combine(_pluginDirectory, assemblyName.Name + ".dll");
            return File.Exists(localPath) ? LoadDependency(localPath) : null;
        }

        private Assembly LoadDependency(string path)
        {
            using var stream = File.OpenRead(path);
            return LoadFromStream(stream);
        }

        internal static bool IsHostSharedAssembly(string? name)
        {
            if (string.IsNullOrEmpty(name)) return false;

            return name == "ACLPlugins.Shared.Contracts" ||
                   name == "ACLPlugins.Core" ||
                   name == "ACLPlugins.Abstractions" ||
                   name == "ACLPlugins.Data" ||
                   name == "ACLPlugins.Content" ||
                   name == "ACLPlugins.UI.Web" ||
                   name == "ACLPlugins.Notifications.Abstractions" ||
                   name == "ACLPlugins.Workflows.Abstractions" ||
                   name == "ACLPlugins.Redis.Abstractions" ||
                   name == "StackExchange.Redis" ||
                   name.StartsWith("Microsoft.FluentUI.AspNetCore.Components", StringComparison.Ordinal);
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            string? libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            if (libraryPath != null)
            {
                return LoadUnmanagedDllFromPath(libraryPath);
            }

            return IntPtr.Zero;
        }
    }
}

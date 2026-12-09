using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Core;
using ACLPlugins.Security;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Runtime.Services
{
    /// <summary>
    /// 从已激活插件扫描 IAppResourceProvider，供菜单配置中心拖拽选用。
    /// </summary>
    public sealed class MenuModuleSource : IMenuModuleSource
    {
        private readonly PluginManager _pluginManager;
        private readonly Shell.IShellHost? _shellHost;

        public MenuModuleSource(PluginManager pluginManager, Shell.IShellHost? shellHost = null)
        {
            _pluginManager = pluginManager;
            _shellHost = shellHost;
        }

        public IReadOnlyList<PluginMenuDeclaration> GetAvailableModules()
        {
            var result = new List<PluginMenuDeclaration>();
            foreach (var plugin in _pluginManager.GetActivePlugins().Where(p => p.IsEnabled))
            {
                var resourceProviders = (plugin.ServiceProvider?
                        .GetServices<IAppResourceProvider>()
                    ?? Enumerable.Empty<IAppResourceProvider>())
                    .Where(provider => provider.GetType().Assembly == plugin.PluginAssembly);

                var module = PermissionCodes.NormalizeModule(plugin.Id);
                foreach (var r in resourceProviders.SelectMany(x => x.GetResources()))
                {
                    string finalPath;
                    if (r.PageType is PageType.VuePage or PageType.ReactPage)
                    {
                        finalPath = $"/ext/{plugin.Manifest.Name}/{r.Path}";
                    }
                    else if (string.IsNullOrEmpty(r.Path))
                    {
                        finalPath = ViewMenuPaths.Qualify(module, $"/view/{r.Code}");
                    }
                    else
                    {
                        finalPath = ViewMenuPaths.Qualify(module, r.Path);
                    }

                    result.Add(new PluginMenuDeclaration
                    {
                        Code = $"{plugin.Id}.{r.Code}",
                        Title = r.Name,
                        Path = finalPath,
                        IconClass = r.MenuIcon ?? "fluent:box-24-regular",
                        PluginName = plugin.Manifest.Name,
                        RequiredPermission = new Permission(
                            PermissionCodes.ForAction(
                                PermissionCodes.NormalizeModule(plugin.Id),
                                r.Code,
                                "View"),
                            $"查看{r.Name}")
                    });
                }
            }

            return result;
        }

        public IReadOnlySet<string> GetServedPaths()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in GetAvailableModules())
            {
                Add(set, m.Path);
            }

            // IMenuRegistrar 登记的页面（含 Blazor 页如 /inbox、/workflow/designer）。
            // 直接读当前这代 Shell 的容器：一个插件都没加载时登记器照样要算进来，不能借某个插件的 ServiceProvider。
            var shellProvider = _shellHost?.ActiveShell?.ServiceProvider
                ?? _pluginManager.GetActivePlugins().Select(p => p.ServiceProvider).FirstOrDefault(sp => sp != null);
            if (shellProvider != null)
            {
                foreach (var registrar in shellProvider.GetServices<IMenuRegistrar>())
                {
                    foreach (var path in registrar.GetServedPaths())
                    {
                        Add(set, ViewMenuPaths.QualifyFromAssembly(registrar.GetType().Assembly, path));
                    }
                }
            }

            return set;

            static void Add(ISet<string> target, string? path)
            {
                var normalized = CustomMenuCatalog.NormalizePath(path);
                if (!string.IsNullOrEmpty(normalized)) target.Add(normalized);
            }
        }
    }
}

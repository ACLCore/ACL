using System;
using System.Linq;
using System.Threading.Tasks;
using ACLPlugins.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Menus.Data
{
    /// <summary>
    /// 插件装载时初始化：空库播种；按 AutoRegisterMenus 合并各模块默认侧栏项。
    /// </summary>
    public static class MenuCatalogSeeder
    {
        public static Task SeedIfNeededAsync(IServiceProvider serviceProvider)
        {
            ArgumentNullException.ThrowIfNull(serviceProvider);
            var store = serviceProvider.GetService<ICustomMenuCatalogStore>();
            if (store == null) return Task.CompletedTask;

            var configuration = serviceProvider.GetService<IConfiguration>();
            var autoRegisterMenus = true;
            var flag = configuration?[$"{MenuOptions.SectionName}:AutoRegisterMenus"];
            if (bool.TryParse(flag, out var parsed))
                autoRegisterMenus = parsed;

            var registrations = Array.Empty<MenuRegistration>();
            if (autoRegisterMenus)
            {
                registrations = serviceProvider.GetServices<IMenuRegistrar>()
                    .Where(r => r.AutoRegisterMenus)
                    .SelectMany(r => r.GetMenus().Select(item => Qualify(r, item)))
                    .Where(i => i.AutoRegisterMenus)
                    .ToArray();
            }

            return store.EnsureSeededAsync(autoRegisterMenus, registrations);
        }

        /// <summary>
        /// 包装过的登记器已经带上模块。直接注册的登记器在这里补一次；已经是两段的地址不会再改。
        /// </summary>
        private static MenuRegistration Qualify(IMenuRegistrar registrar, MenuRegistration item)
        {
            var path = ViewMenuPaths.QualifyFromAssembly(registrar.GetType().Assembly, item.Path);
            if (string.Equals(path, item.Path, StringComparison.Ordinal)) return item;
            return new MenuRegistration
            {
                Code = item.Code,
                Title = item.Title,
                ParentCode = item.ParentCode,
                Path = path,
                IconClass = item.IconClass,
                PermissionCode = item.PermissionCode,
                SortOrder = item.SortOrder,
                IsSystem = item.IsSystem,
                Expanded = item.Expanded,
                AutoRegisterMenus = item.AutoRegisterMenus
            };
        }
    }
}

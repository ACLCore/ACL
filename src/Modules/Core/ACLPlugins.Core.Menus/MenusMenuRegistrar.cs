using System.Collections.Generic;
using ACLPlugins.Core;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Menus
{
    /// <summary>
    /// 菜单模块默认侧栏：权限/系统设置文件夹、系统菜单、系统插件。
    /// </summary>
    public sealed class MenusMenuRegistrar : IMenuRegistrar
    {
        public bool AutoRegisterMenus => true;

        public IEnumerable<MenuRegistration> GetMenus()
        {
            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.SecurityFolderCode,
                Title = "访问控制",
                ParentCode = CustomMenuCatalog.SystemRootCode,
                IconClass = "fluent:shield-keyhole-16-regular",
                SortOrder = 0,
                Expanded = true,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.SystemSettingsFolderCode,
                Title = "系统设置",
                ParentCode = CustomMenuCatalog.SystemRootCode,
                IconClass = "fluent:options-16-regular",
                SortOrder = 1,
                Expanded = true,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.MenuBuilderModuleCode,
                Title = "系统菜单",
                ParentCode = CustomMenuCatalog.SystemSettingsFolderCode,
                Path = "/menu-builder",
                IconClass = "fluent:navigation-16-regular",
                PermissionCode = PermissionCodes.MenuManage,
                IsSystem = true,
                SortOrder = 0,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.PluginsFolderCode,
                Title = "插件",
                ParentCode = CustomMenuCatalog.SystemRootCode,
                IconClass = "fluent:box-16-regular",
                IsSystem = true,
                SortOrder = 2,
                Expanded = true,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.PluginListModuleCode,
                Title = "插件列表",
                ParentCode = CustomMenuCatalog.PluginsFolderCode,
                Path = "/plugin-manager",
                IconClass = "fluent:apps-list-16-regular",
                IsSystem = true,
                SortOrder = 0,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.PluginLogModuleCode,
                Title = "插件日志",
                ParentCode = CustomMenuCatalog.PluginsFolderCode,
                Path = "/plugin-log",
                IconClass = "fluent:history-16-regular",
                SortOrder = 1,
                AutoRegisterMenus = true
            };
        }
    }
}

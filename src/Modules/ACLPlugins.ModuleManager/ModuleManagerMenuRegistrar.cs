using System.Collections.Generic;
using ACLPlugins.Core;

namespace ACLPlugins.ModuleManager
{
    /// <summary>
    /// 系统 → 插件 → 模块定义。父目录由菜单模块登记，这里只挂本页。
    /// </summary>
    public sealed class ModuleManagerMenuRegistrar : IMenuRegistrar
    {
        public bool AutoRegisterMenus => true;

        public IEnumerable<MenuRegistration> GetMenus()
        {
            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.ModuleDefinitionModuleCode,
                Title = "模块定义",
                ParentCode = CustomMenuCatalog.PluginsFolderCode,
                Path = "/view/SysModule",
                IconClass = "fluent:puzzle-piece-16-regular",
                IsSystem = true,
                SortOrder = 1,
                AutoRegisterMenus = true
            };
        }
    }
}

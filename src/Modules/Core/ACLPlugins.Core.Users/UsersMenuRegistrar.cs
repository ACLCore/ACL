using System.Collections.Generic;
using ACLPlugins.Core;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Users
{
    /// <summary>
    /// 用户模块默认侧栏：权限 → 用户管理 / 登录日志。
    /// </summary>
    public sealed class UsersMenuRegistrar : IMenuRegistrar
    {
        public bool AutoRegisterMenus => true;

        public IEnumerable<MenuRegistration> GetMenus()
        {
            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.UsersModuleCode,
                Title = "用户管理",
                ParentCode = CustomMenuCatalog.SecurityFolderCode,
                Path = "/view/SysUser",
                IconClass = "fluent:person-16-regular",
                PermissionCode = PermissionCodes.UserView,
                IsSystem = true,
                SortOrder = 0,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.LoginLogModuleCode,
                Title = "登录日志",
                ParentCode = CustomMenuCatalog.SecurityFolderCode,
                Path = "/view/SysLoginLog",
                IconClass = "fluent:person-clock-16-regular",
                PermissionCode = PermissionCodes.LoginLogView,
                IsSystem = true,
                SortOrder = 4,
                AutoRegisterMenus = true
            };
        }
    }
}

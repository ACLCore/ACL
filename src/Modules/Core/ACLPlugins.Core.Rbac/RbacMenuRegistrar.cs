using System.Collections.Generic;
using ACLPlugins.Core;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// RBAC 模块默认侧栏：权限 → 组织管理 / 角色管理 / 用户组管理 / 授权变更审计。
    /// </summary>
    public sealed class RbacMenuRegistrar : IMenuRegistrar
    {
        public bool AutoRegisterMenus => true;

        public IEnumerable<MenuRegistration> GetMenus()
        {
            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.OrgsModuleCode,
                Title = "组织管理",
                ParentCode = CustomMenuCatalog.SecurityFolderCode,
                Path = "/view/SysOrg",
                IconClass = "fluent:organization-16-regular",
                PermissionCode = PermissionCodes.OrgView,
                IsSystem = true,
                SortOrder = 0,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.RolesModuleCode,
                Title = "角色管理",
                ParentCode = CustomMenuCatalog.SecurityFolderCode,
                Path = "/view/SysRole",
                IconClass = "fluent:people-team-16-regular",
                PermissionCode = PermissionCodes.RoleView,
                IsSystem = true,
                SortOrder = 1,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.UserGroupsModuleCode,
                Title = "用户组管理",
                ParentCode = CustomMenuCatalog.SecurityFolderCode,
                Path = "/view/SysUserGroup",
                IconClass = "fluent:people-community-16-regular",
                PermissionCode = PermissionCodes.UserGroupView,
                IsSystem = true,
                SortOrder = 2,
                AutoRegisterMenus = true
            };

            yield return new MenuRegistration
            {
                Code = CustomMenuCatalog.RbacAuditModuleCode,
                Title = "授权变更审计",
                ParentCode = CustomMenuCatalog.SecurityFolderCode,
                Path = "/view/SysRbacAuditLog",
                IconClass = "fluent:history-16-regular",
                PermissionCode = PermissionCodes.RbacAuditView,
                IsSystem = true,
                SortOrder = 3,
                AutoRegisterMenus = true
            };
        }
    }
}

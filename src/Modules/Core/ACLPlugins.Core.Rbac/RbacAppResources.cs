using System.Collections.Generic;
using ACLPlugins.Core;
using ACLPlugins.Abstractions;
using ACL.SharedEntities;

namespace ACLPlugins.Core.Rbac
{
    /// <summary>
    /// RBAC 模块菜单与资源提供者
    /// </summary>
    public class RbacAppResources : IAppResourceProvider
    {
        public IEnumerable<AppResource> GetResources()
        {
            return new List<AppResource>
            {
                new AppResource
                {
                    Code = "SysOrg",
                    Name = "组织管理",
                    Category = "权限管理",
                    MenuIcon = "fluent:organization-24-regular",
                    EntityType = typeof(SysOrg)
                },
                new AppResource
                {
                    Code = "SysRole",
                    Name = "系统角色管理",
                    Category = "权限管理",
                    MenuIcon = "fluent:shield-keyhole-24-regular",
                    EntityType = typeof(SysRole)
                },
                new AppResource
                {
                    Code = "SysUserGroup",
                    Name = "用户组管理",
                    Category = "权限管理",
                    MenuIcon = "fluent:people-community-24-regular",
                    EntityType = typeof(SysUserGroup)
                },
                new AppResource
                {
                    Code = "SysRbacAuditLog",
                    Name = "授权变更审计",
                    Category = "权限管理",
                    MenuIcon = "fluent:history-24-regular",
                    EntityType = typeof(SysRbacAuditLog)
                }
            };
        }
    }
}

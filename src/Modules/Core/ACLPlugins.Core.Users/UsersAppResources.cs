using System.Collections.Generic;
using ACLPlugins.Core;
using ACLPlugins.Abstractions;
using ACL.SharedEntities;

namespace ACLPlugins.Core.Users
{
    /// <summary>
    /// 用户模块菜单与资源提供者
    /// </summary>
    public class UsersAppResources : IAppResourceProvider
    {
        public IEnumerable<AppResource> GetResources()
        {
            return new List<AppResource>
            {
                new AppResource
                {
                    Code = "SysUser",
                    Name = "系统用户管理",
                    Category = "权限管理",
                    MenuIcon = "fluent:person-24-regular",
                    EntityType = typeof(SysUser)
                },
                new AppResource
                {
                    Code = "SysLoginLog",
                    Name = "登录日志",
                    Category = "权限管理",
                    MenuIcon = "fluent:person-clock-24-regular",
                    EntityType = typeof(SysLoginLog)
                },
                new AppResource
                {
                    Code = "UserProfile",
                    Name = "个人中心",
                    Category = "个人管理",
                    Path = "/user/profile",
                    PageType = PageType.BlazorPage,
                    MenuIcon = "fluent:person-circle-24-regular"
                }
            };
        }
    }
}
